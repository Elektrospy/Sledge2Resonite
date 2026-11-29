using System.IO;

namespace Sledge2Resonite.Content;

/// <summary>
/// A source of game files addressed by their path inside the game folder ("materials/models/foo.vtf"): a folder on
/// disk, a VPK archive, or several of them in search order. Lookups ignore case, as Source does.
/// </summary>
internal interface IContentProvider
{
    /// <summary>What this provider reads from, for the log.</summary>
    string Description { get; }

    bool Exists(string path);

    /// <summary>
    /// Opens the file for reading, or returns null when it does not exist or cannot be read. The caller disposes
    /// the stream.
    /// </summary>
    Stream Open(string path);
}
