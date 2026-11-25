using System.Text.RegularExpressions;
using EventFlow.Application.Media;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Media;

public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>Folder for uploaded files; relative paths are resolved from the app's content root.</summary>
    public string LocalRoot { get; set; } = "storage";
}

/// <summary>
/// Files on local disk. Every key is checked against a strict pattern and resolved inside the
/// root folder, so no key (even a hand-crafted one in a media URL) can reach other files.
/// </summary>
public sealed partial class LocalFileStorage : IFileStorage
{
    private readonly string _root;

    public LocalFileStorage(IOptions<StorageOptions> options, Microsoft.Extensions.Hosting.IHostEnvironment environment)
        : this(Path.GetFullPath(Path.Combine(environment.ContentRootPath, options.Value.LocalRoot)))
    {
    }

    public LocalFileStorage(string rootPath)
    {
        _root = Path.GetFullPath(rootPath);
        Directory.CreateDirectory(_root);
    }

    /// <summary>Keys look like "events/{guid}/{32 hex}.png": lowercase letters, digits, '-', '/' and one extension.</summary>
    public static bool IsValidKey(string? key) => key is not null && key.Length <= 200 && KeyPattern().IsMatch(key);

    public async Task SaveAsync(string key, Stream content, CancellationToken cancellationToken)
    {
        var path = PathFor(key) ?? throw new ArgumentException("Invalid storage key.", nameof(key));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Write to a temporary file first, so a half-written upload is never served.
        var temp = path + ".tmp";
        await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            await content.CopyToAsync(file, cancellationToken);
        }
        File.Move(temp, path, overwrite: false);
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken)
    {
        var path = PathFor(key);
        return Task.FromResult<Stream?>(path is not null && File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true)
            : null);
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        var path = PathFor(key);
        if (path is not null && File.Exists(path))
        {
            File.Delete(path);
        }
        return Task.CompletedTask;
    }

    private string? PathFor(string key)
    {
        if (!IsValidKey(key))
        {
            return null;
        }
        var full = Path.GetFullPath(Path.Combine(_root, key));
        // Defence in depth: even a valid-looking key must stay inside the root.
        return full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? full : null;
    }

    [GeneratedRegex("^[a-z0-9-]+(/[a-z0-9-]+)*\\.(jpg|png|webp)$")]
    private static partial Regex KeyPattern();
}
