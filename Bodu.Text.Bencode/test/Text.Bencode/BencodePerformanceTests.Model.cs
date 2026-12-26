// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodePerformanceTests.Model.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Bencode;

// The model the operations read and write. It holds only what Bencode has a form for: integers, text, lists and
// dictionaries.
public partial class BencodePerformanceTests
{
    /// <summary>
    /// The description of a set of files, as a torrent's metadata gives it.
    /// </summary>
    public sealed class FileSet
    {
        /// <summary>
        /// Gets or sets the name of the set.
        /// </summary>
        /// <value>The name.</value>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets when the set was created, in seconds since the Unix epoch.
        /// </summary>
        /// <value>The time.</value>
        public long Created { get; set; }

        /// <summary>
        /// Gets or sets the addresses of the set's trackers, grouped by tier.
        /// </summary>
        /// <value>The tiers.</value>
        public List<List<string>> Trackers { get; set; } = [];

        /// <summary>
        /// Gets or sets the files of the set.
        /// </summary>
        /// <value>The files.</value>
        public List<FileEntry> Files { get; set; } = [];

        /// <summary>
        /// Gets or sets how many peers hold each file, by the file's name.
        /// </summary>
        /// <value>The counts.</value>
        public Dictionary<string, int> Peers { get; set; } = [];

        /// <summary>
        /// Creates a set.
        /// </summary>
        /// <param name="fileCount">The number of files in the set.</param>
        /// <returns>The set, which is the same for the same number.</returns>
        public static FileSet Create(int fileCount)
        {
            var set = new FileSet
            {
                Name = "A set of files",
                Created = 1_779_867_120,
                Trackers = [["https://tracker-0.example.com/announce", "https://tracker-1.example.com/announce"], ["https://backup.example.com/announce"]],
            };
            for (int i = 0; i < fileCount; i++)
            {
                set.Files.Add(new FileEntry
                {
                    Path = ["archive", $"part-{i / 10}", $"file-{i}.bin"],
                    Length = 1_048_576L * (i + 1),
                    Blocks = [i, i + 1, i + 2, i + 3],
                    Modified = 1_779_867_120 + i,
                    MediaType = "application/octet-stream",
                });
                set.Peers.Add($"file-{i}.bin", i % 50);
            }

            return set;
        }
    }

    /// <summary>
    /// A file of a <see cref="FileSet" />.
    /// </summary>
    public sealed class FileEntry
    {
        /// <summary>
        /// Gets or sets the parts of the file's path.
        /// </summary>
        /// <value>The parts.</value>
        public List<string> Path { get; set; } = [];

        /// <summary>
        /// Gets or sets the length of the file.
        /// </summary>
        /// <value>The length, in bytes.</value>
        public long Length { get; set; }

        /// <summary>
        /// Gets or sets the blocks the file occupies.
        /// </summary>
        /// <value>The numbers of the blocks.</value>
        public int[] Blocks { get; set; } = [];

        /// <summary>
        /// Gets or sets when the file was last changed, in seconds since the Unix epoch.
        /// </summary>
        /// <value>The time.</value>
        public long Modified { get; set; }

        /// <summary>
        /// Gets or sets the kind of the file's content.
        /// </summary>
        /// <value>The media type.</value>
        public string MediaType { get; set; } = string.Empty;
    }
}
