// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DelimitedSerializer.Streaming.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;

using Bodu.Text.Delimited.Reader;
using Bodu.Text.Delimited.Writer;
using Bodu.Text.Serialization;

namespace Bodu.Text.Delimited;

public static partial class DelimitedSerializer
{
    /// <summary>The initial size of the rented read buffer for incremental stream deserialization.</summary>
    private const int StreamReadChunkSize = 16 * 1024;

    /// <summary>The pending-byte threshold at which incremental stream serialization flushes to the destination.</summary>
    private const int StreamWriteFlushThreshold = 32 * 1024;

    /// <summary>
    /// Asynchronously serializes an asynchronous sequence of records as delimited text to the supplied stream, writing
    /// incrementally as records arrive.
    /// </summary>
    /// <typeparam name="TRecord">The record type.</typeparam>
    /// <param name="destination">The destination stream.</param>
    /// <param name="records">The asynchronous record sequence.</param>
    /// <param name="options">The serializer options, or <see langword="null" /> to use the defaults.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A task that completes when all records have been written.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="destination" /> or <paramref name="records" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="DelimitedSerializationException">
    /// Thrown when <typeparamref name="TRecord" /> is not a record type but a scalar or a collection, or when a member
    /// of it is not a scalar, or one declared as <see cref="object" /> holds a value that is not.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when the delimiter, quote or comment character of <paramref name="options" /> cannot be used by the
    /// writer (see <see cref="Writer.DelimitedWriterOptions" />).
    /// </exception>
    /// <remarks>
    /// The sequence is never materialized: each record is encoded as it is produced and flushed to
    /// <paramref name="destination" /> in bounded batches, so memory use is independent of the sequence length. The
    /// header row (for a POCO record type, unless <see cref="DelimitedSerializerOptions.NoHeader" /> is set) is emitted
    /// before the first record, or on its own when the sequence has no records.
    /// </remarks>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    public static async ValueTask SerializeAsync<TRecord>(Stream destination, IAsyncEnumerable<TRecord> records, DelimitedSerializerOptions? options = null, CancellationToken cancellationToken = default)
    {
        ThrowHelper.ThrowIfNull(destination);
        ThrowHelper.ThrowIfNull(records);

        DelimitedSerializerOptions effective = options ?? DelimitedSerializerOptions.Default;
        effective.MakeReadOnly();

        // The per-record writers validate the options too, but an empty sequence creates none, so validate up front.
        DelimitedWriterOptions writerOptions = effective.ToWriterOptions();
        DelimitedThrowHelper.ThrowIfUnusableDialect(writerOptions, nameof(options));

        bool isStringArray = typeof(TRecord) == typeof(string[]);
        FlatMemberDescriptor[] members = isStringArray ? [] : GetRecordMembers(typeof(TRecord), effective, reading: false);

        var buffer = new ArrayBufferWriter<byte>();
        bool headerPending = !isStringArray && !writerOptions.NoHeader;
        bool documentStarted = false;

        // Each record is encoded by a writer of its own, since a writer cannot be held across an await, but the
        // writers share one set of field lists, and the header is written here rather than by them.
        DelimitedWriterOptions recordOptions = writerOptions with { NoHeader = true };
        var fieldLists = new StreamingFieldLists();

        await foreach (TRecord record in records.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (record is null)
                continue;

            headerPending = WriteStreamingRecord(buffer, record, members, isStringArray, recordOptions, headerPending, documentStarted, fieldLists);
            documentStarted = true;

            if (buffer.WrittenCount >= StreamWriteFlushThreshold)
            {
                await destination.WriteAsync(buffer.WrittenMemory, cancellationToken).ConfigureAwait(false);
                buffer.Clear();
            }
        }

        // The header row comes from the record type, so a sequence without records still writes it.
        if (headerPending)
            WriteStreamingHeader(buffer, members, recordOptions);

        if (buffer.WrittenCount > 0)
            await destination.WriteAsync(buffer.WrittenMemory, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Asynchronously deserializes the delimited content of the supplied stream, reading incrementally and yielding
    /// each record as soon as its terminating line ending has been read.
    /// </summary>
    /// <typeparam name="TRecord">The record type.</typeparam>
    /// <param name="source">The source stream.</param>
    /// <param name="options">The serializer options, or <see langword="null" /> to use the defaults.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An asynchronous sequence of records.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="source" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="DelimitedFormatException">Thrown when the content is not valid delimited data.</exception>
    /// <exception cref="DelimitedSerializationException">
    /// Thrown when <typeparamref name="TRecord" /> is not a record type, has no public parameterless constructor or has
    /// a member whose type is not a scalar, or when a record cannot be mapped.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when the delimiter, quote or comment character of <paramref name="options" /> cannot be used by the
    /// reader (see <see cref="Reader.DelimitedReaderOptions" />).
    /// </exception>
    /// <remarks>
    /// <para>
    /// The stream is consumed in segments: only the bytes of records not yet terminated remain buffered, so memory use
    /// is bounded by the longest single record rather than the document. A UTF-8 byte-order mark is skipped only at the
    /// start of the stream; a U+FEFF that starts a later record, whichever segment it starts, is field content, as it
    /// is for <see cref="Deserialize{TRecord}(Stream, DelimitedSerializerOptions?)" />.
    /// </para>
    /// <para>
    /// A record is yielded as soon as its line ending has been read, a line feed or a complete CRLF, even while the
    /// stream stays open. A record is held back only while its end is not yet known: inside a quoted field, or before
    /// its line ending has arrived, since more of its last field could follow; and when the input read so far ends with
    /// a carriage return, which could be the first half of a CRLF. The end of the stream completes a record held back
    /// for either reason. A malformed tail is retried as later segments arrive and only surfaces as a
    /// <see cref="DelimitedFormatException" /> once the end of the stream confirms it.
    /// </para>
    /// <para>
    /// Every <see cref="DelimitedFormatException" /> reports its line and byte offset counted from the start of the
    /// stream, as <see cref="Deserialize{TRecord}(Stream, DelimitedSerializerOptions?)" /> does, whichever read held
    /// the error; an offset greater than <see cref="int.MaxValue" /> is reported as <see langword="null" />.
    /// </para>
    /// <para>
    /// The arguments, the dialect and <typeparamref name="TRecord" /> are validated when the method is called, so an
    /// <see cref="ArgumentNullException" />, an <see cref="ArgumentException" />, or a
    /// <see cref="DelimitedSerializationException" /> for an unusable record type is thrown before the sequence is
    /// enumerated. A <see cref="DelimitedFormatException" />, and a <see cref="DelimitedSerializationException" /> for
    /// a record that cannot be mapped, are thrown while it is enumerated.
    /// </para>
    /// </remarks>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    public static IAsyncEnumerable<TRecord> DeserializeAsyncEnumerableAsync<TRecord>(Stream source, DelimitedSerializerOptions? options = null, CancellationToken cancellationToken = default)
    {
        ThrowHelper.ThrowIfNull(source);

        DelimitedSerializerOptions effective = options ?? DelimitedSerializerOptions.Default;
        effective.MakeReadOnly();

        // Validate before the sequence is returned, so that unusable options fail at the call and without consuming the
        // stream.
        DelimitedReaderOptions readerOptions = effective.ToReaderOptions();
        DelimitedThrowHelper.ThrowIfUnusableDialect(readerOptions, nameof(options));

        bool isStringArray = typeof(TRecord) == typeof(string[]);
        FlatMemberDescriptor[] members = isStringArray ? [] : GetRecordMembers(typeof(TRecord), effective, reading: true);

        return DeserializeAsyncEnumerableCoreAsync<TRecord>(source, effective, readerOptions, isStringArray, members, cancellationToken);
    }

    /// <summary>
    /// Reads the records of an already validated incremental deserialization, yielding each record as soon as its
    /// terminating line ending has been read.
    /// </summary>
    /// <typeparam name="TRecord">The record type.</typeparam>
    /// <param name="source">The source stream.</param>
    /// <param name="effective">The read-only serializer options.</param>
    /// <param name="readerOptions">The validated reader options.</param>
    /// <param name="isStringArray">Whether the record type is a positional <see cref="string" /> array.</param>
    /// <param name="members">The mapped members of the POCO record type.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An asynchronous sequence of records.</returns>
    /// <exception cref="DelimitedFormatException">Thrown when the content is not valid delimited data.</exception>
    /// <exception cref="DelimitedSerializationException">Thrown when a record cannot be mapped.</exception>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    private static async IAsyncEnumerable<TRecord> DeserializeAsyncEnumerableCoreAsync<TRecord>(
        Stream source,
        DelimitedSerializerOptions effective,
        DelimitedReaderOptions readerOptions,
        bool isStringArray,
        FlatMemberDescriptor[] members,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(StreamReadChunkSize);
        try
        {
            int buffered = 0;
            bool finalBlock = false;
            List<string>? headers = null;

            // The member-to-column map of the header, built once the header is known.
            List<string>? mappedHeaders = null;
            int[]? columns = null;
            var rows = new List<(string[] Fields, int Line, long Offset)>();

            // The line and offset, in the whole stream, of the buffer's first byte, so that every error reports its
            // position in the stream rather than in the segment being parsed.
            int segmentLine = 1;
            long segmentOffset = 0;

            while (true)
            {
                if (!finalBlock)
                {
                    if (buffered == buffer.Length)
                    {
                        byte[] grown = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                        buffer.AsSpan(0, buffered).CopyTo(grown);
                        ArrayPool<byte>.Shared.Return(buffer);
                        buffer = grown;
                    }

                    int read = await source.ReadAsync(buffer.AsMemory(buffered, buffer.Length - buffered), cancellationToken).ConfigureAwait(false);
                    if (read == 0)
                        finalBlock = true;
                    else
                        buffered += read;
                }

                rows.Clear();
                int consumed = ParseCompleteRecords(buffer.AsSpan(0, buffered), finalBlock, readerOptions, rows, ref headers, ref segmentLine, segmentOffset);

                if (consumed > 0)
                {
                    buffer.AsSpan(consumed, buffered - consumed).CopyTo(buffer);
                    buffered -= consumed;
                    segmentOffset += consumed;
                }

                if (!isStringArray && !ReferenceEquals(headers, mappedHeaders))
                {
                    mappedHeaders = headers;
                    columns = CreateColumnMap(headers ?? [], members, typeof(TRecord), effective);
                }

                foreach ((string[] row, int line, long offset) in rows)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (SkipContinuationRow(row, line, offset, headers, readerOptions))
                        continue;

                    yield return isStringArray
                        ? (TRecord)(object)row
                        : (TRecord)BindRecord(row, columns, members, typeof(TRecord));
                }

                if (finalBlock)
                    yield break;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Encodes the header row on its own into the batch buffer, for a sequence that ended without a record.
    /// </summary>
    /// <param name="destination">The batch buffer.</param>
    /// <param name="members">The mapped members of the POCO record type.</param>
    /// <param name="writerOptions">The writer options, with the header row suppressed.</param>
    private static void WriteStreamingHeader(IBufferWriter<byte> destination, FlatMemberDescriptor[] members, DelimitedWriterOptions writerOptions)
    {
        var writer = new Utf8DelimitedWriter(destination, writerOptions);
        writer.WriteStartArray();
        WriteHeaderRow(ref writer, members);
        writer.WriteEndArray();
        writer.Flush();
    }

    /// <summary>
    /// Encodes one POCO record - preceded by the header row when it is still pending - into the batch buffer, quoting
    /// each field as a per-record writer would, and formatting each scalar member through its typed accessor.
    /// </summary>
    /// <param name="destination">The batch buffer.</param>
    /// <param name="record">The record instance.</param>
    /// <param name="members">The mapped members of the record type.</param>
    /// <param name="writerOptions">The writer options, with the header row suppressed.</param>
    /// <param name="headerPending">Whether the header row has not yet been emitted.</param>
    /// <param name="documentStarted">Whether an earlier record has already been written to the document.</param>
    /// <exception cref="DelimitedSerializationException">
    /// Thrown when a member declared as <see cref="object" /> holds a value that is not a scalar.
    /// </exception>
    /// <remarks>
    /// The header row and the record are positional rows, as a per-record writer writes them, so a field begins the
    /// document only when no earlier record has been written and, for the record's own row, no header row precedes it.
    /// The record is written to the batch buffer once it is encoded whole.
    /// </remarks>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    private static void WriteStreamingPoco(
        IBufferWriter<byte> destination,
        object record,
        FlatMemberDescriptor[] members,
        DelimitedWriterOptions writerOptions,
        bool headerPending,
        bool documentStarted)
    {
        int readable = 0;
        foreach (FlatMemberDescriptor member in members)
        {
            if (member.CanRead)
                readable++;
        }

        bool isOnly = readable == 1;
        bool rowWritten = documentStarted;
        Span<byte> utf8 = stackalloc byte[FlatMemberAccessor.Utf8BufferLength];
        var encoder = new DelimitedRowEncoder(writerOptions);
        try
        {
            if (headerPending)
            {
                foreach (FlatMemberDescriptor member in members)
                {
                    if (member.CanRead)
                        encoder.WriteField(member.Name, isOnly, rowWritten);
                }

                encoder.EndRow();
                rowWritten = true;
            }

            (record as IOnSerializing)?.OnSerializing();

            foreach (FlatMemberDescriptor member in members)
            {
                if (member.CanRead)
                    EncodeField(ref encoder, record, member, isOnly, rowWritten, utf8);
            }

            encoder.EndRow();
            destination.Write(encoder.Written);

            (record as IOnSerialized)?.OnSerialized();
        }
        finally
        {
            encoder.Dispose();
        }
    }

    /// <summary>
    /// Encodes one record - preceded by the header row when it is still pending - into the batch buffer using a fresh
    /// per-record writer over the shared field lists, which is safe because delimited rows are self-contained.
    /// </summary>
    /// <param name="destination">The batch buffer.</param>
    /// <param name="record">The record instance.</param>
    /// <param name="members">The mapped members for a POCO record type.</param>
    /// <param name="isStringArray">Whether the record type is a positional <see cref="string" /> array.</param>
    /// <param name="writerOptions">The writer options, with the header row suppressed.</param>
    /// <param name="headerPending">Whether the header row has not yet been emitted.</param>
    /// <param name="documentStarted">Whether an earlier record has already been written to the document.</param>
    /// <param name="fieldLists">The field lists every record's writer shares.</param>
    /// <returns>The new header-pending state.</returns>
    [RequiresUnreferencedCode(RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    private static bool WriteStreamingRecord(
        IBufferWriter<byte> destination,
        object record,
        FlatMemberDescriptor[] members,
        bool isStringArray,
        DelimitedWriterOptions writerOptions,
        bool headerPending,
        bool documentStarted,
        StreamingFieldLists fieldLists)
    {
        if (!isStringArray)
        {
            WriteStreamingPoco(destination, record, members, writerOptions, headerPending, documentStarted);
            return false;
        }

        // Header emission is handled here, so the per-record writer must never emit its own. A later record's writer
        // continues the document, so it quotes a leading U+FEFF only where the buffered serializer's single writer does.
        var writer = new Utf8DelimitedWriter(
            destination,
            writerOptions,
            continuesDocument: documentStarted,
            fieldLists.Headers,
            fieldLists.Names,
            fieldLists.Values);
        writer.WriteStartArray();

        if (headerPending)
        {
            writer.WriteStartArray();
            foreach (FlatMemberDescriptor member in members)
            {
                if (member.CanRead)
                    writer.WriteString(member.Name);
            }

            writer.WriteEndArray();
        }

        if (isStringArray)
        {
            WriteStringArrayRecord(ref writer, (string[])record);
        }
        else
        {
            (record as IOnSerializing)?.OnSerializing();

            writer.WriteStartArray();
            foreach (FlatMemberDescriptor member in members)
            {
                if (member.CanRead)
                    writer.WriteString(MemberValueToString(record, member));
            }

            writer.WriteEndArray();

            (record as IOnSerialized)?.OnSerialized();
        }

        writer.WriteEndArray();
        writer.Flush();

        return false;
    }

    /// <summary>
    /// Parses every record of the buffered segment that is provably complete, reporting how many bytes those records
    /// consumed so the caller can compact the buffer.
    /// </summary>
    /// <param name="data">The buffered segment.</param>
    /// <param name="finalBlock">Whether the segment is the end of the stream.</param>
    /// <param name="options">The reader options.</param>
    /// <param name="rows">
    /// The accumulator that receives the complete records' decoded fields, each with the line and offset in the stream
    /// at which the record starts.
    /// </param>
    /// <param name="headers">
    /// The captured header columns; <see langword="null" /> until the header row is proven complete, after which
    /// continuation segments parse positionally.
    /// </param>
    /// <param name="firstLine">
    /// The line, in the stream, of the segment's first byte; advanced to the line after the last accepted record.
    /// </param>
    /// <param name="firstOffset">The offset, in the stream, of the segment's first byte.</param>
    /// <returns>The number of bytes consumed by the accepted records (and the header row on first capture).</returns>
    /// <exception cref="DelimitedFormatException">
    /// Thrown when the segment is malformed and <paramref name="finalBlock" /> shows no further data can complete it.
    /// </exception>
    private static int ParseCompleteRecords(
        ReadOnlySpan<byte> data,
        bool finalBlock,
        DelimitedReaderOptions options,
        List<(string[] Fields, int Line, long Offset)> rows,
        ref List<string>? headers,
        ref int firstLine,
        long firstOffset)
    {
        // The first pass parses in the configured header mode so the reader applies its own header policies; once the
        // header is captured, continuation segments no longer contain it and must parse positionally.
        DelimitedReaderOptions passOptions = headers is null ? options : options with { NoHeader = true };
        var reader = new Utf8DelimitedReader(data, passOptions, firstLine, firstOffset);

        var pending = new List<(string[] Fields, int Line, long Offset)>();
        var recordEnds = new List<(int Offset, int Line)>();
        List<string>? current = null;
        int depth = 0;

        try
        {
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case DelimitedTokenType.StartArray:
                    case DelimitedTokenType.StartObject:
                        if (++depth == 2)
                            current = [];
                        break;

                    case DelimitedTokenType.EndArray:
                    case DelimitedTokenType.EndObject:
                        if (depth == 2 && current is not null)
                        {
                            pending.Add(([.. current], reader.RecordLine, reader.RecordOffset));
                            recordEnds.Add((reader.BytesConsumed, reader.LineNumber));
                            current = null;
                        }

                        depth--;
                        break;

                    case DelimitedTokenType.String:
                        current?.Add(reader.GetString());
                        break;

                    default:
                        break;
                }
            }
        }
        catch (DelimitedFormatException) when (!finalBlock)
        {
            // The tail may be a record split at the segment boundary (for example inside a quoted field); records
            // completed before the failure remain usable, and the tail is retried once more data arrives.
        }

        // A record whose end coincides with the segment end is complete when it ended with a line feed, alone or as the
        // second half of a CRLF. Otherwise it could still grow: its last field could continue, or the carriage return
        // it ended with could be followed by a line feed. Such a record is accepted only when data follows it or the
        // stream has ended.
        int accepted = 0;
        int consumed = 0;
        for (int i = 0; i < pending.Count; i++)
        {
            int end = recordEnds[i].Offset;
            if (end < data.Length || finalBlock || data[end - 1] == (byte)'\n')
            {
                accepted = i + 1;
                consumed = end;
            }
        }

        for (int i = 0; i < accepted; i++)
            rows.Add(pending[i]);

        // The next segment starts where the last accepted record ended, on the line after it.
        if (accepted > 0)
            firstLine = recordEnds[accepted - 1].Line;

        // The header row shares the completeness rule: it is trusted once a record beyond it is accepted, or once the
        // stream ends.
        if (headers is null && (accepted > 0 || finalBlock))
            headers = [.. reader.Headers];

        return consumed;
    }

    /// <summary>
    /// Applies the strict field-count policy to a row parsed from a positional continuation segment, where the reader
    /// itself no longer sees the header to enforce it.
    /// </summary>
    /// <param name="row">The decoded row.</param>
    /// <param name="line">The line, in the stream, on which the row's record starts.</param>
    /// <param name="offset">The offset, in the stream, at which the row's record starts.</param>
    /// <param name="headers">The captured header columns, or <see langword="null" /> in headerless mode.</param>
    /// <param name="options">The reader options.</param>
    /// <returns><see langword="true" /> when the row should be skipped.</returns>
    /// <exception cref="DelimitedFormatException">
    /// Thrown when the row violates the strict field count and the malformed-record policy is
    /// <see cref="DelimitedMalformedRecordBehavior.Throw" />.
    /// </exception>
    private static bool SkipContinuationRow(string[] row, int line, long offset, List<string>? headers, DelimitedReaderOptions options)
    {
        if (options.NoHeader ||
            headers is null ||
            headers.Count == 0 ||
            options.FieldCountBehavior != DelimitedFieldCountBehavior.Strict ||
            row.Length == headers.Count)
        {
            return false;
        }

        if (options.MalformedRecordBehavior == DelimitedMalformedRecordBehavior.SkipRecord)
            return true;

        throw new DelimitedFormatException(
            string.Format(CultureInfo.CurrentCulture, DelimitedResourceStrings.Format_Invalid_DelimitedFieldCount, headers.Count, row.Length), line, offset);
    }
}
