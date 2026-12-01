using Android.Content;
using Android.Provider;
using AUri = Android.Net.Uri;

namespace Keeb.App;

/// <summary>
/// A GIF folder the user picked (Settings.GifFolder, a document-tree URI): its GIFs, newest first, for the GIF panel's
/// folder tab. keeb holds read access to that folder only (a persisted permission the user granted by picking it),
/// reads it only while the panel or the settings page is open, and never writes to it.
/// </summary>
public static class GifFolder
{
    public sealed record Gif(AUri Uri, string Name, long Modified);

    /// <summary>Most GIFs listed from one folder (subfolders included), so a huge folder can't stall the panel.</summary>
    public const int Limit = 1000;

    /// <summary>Whether keeb still may read the folder: false after a restore onto another phone, or if the folder's access was revoked.</summary>
    public static bool CanRead(Context context, string tree) =>
        context.ContentResolver?.PersistedUriPermissions.Any(p => p.IsReadPermission && p.Uri?.ToString() == tree) == true;

    /// <summary>Keeps read access to a picked folder across restarts, and lets go of the one it replaces.</summary>
    public static void Keep(Context context, AUri tree, string? old)
    {
        var resolver = context.ContentResolver!;
        resolver.TakePersistableUriPermission(tree, ActivityFlags.GrantReadUriPermission);
        if (old is not null && old != tree.ToString()) Release(context, old);
    }

    public static void Release(Context context, string tree)
    {
        try { context.ContentResolver!.ReleasePersistableUriPermission(AUri.Parse(tree)!, ActivityFlags.GrantReadUriPermission); }
        catch (Java.Lang.SecurityException) { } // already gone
    }

    /// <summary>The folder's name as the phone shows it, else null when it can't be read.</summary>
    public static string? Name(Context context, string tree)
    {
        try
        {
            var uri = AUri.Parse(tree)!;
            var doc = DocumentsContract.BuildDocumentUriUsingTree(uri, DocumentsContract.GetTreeDocumentId(uri))!;
            using var c = context.ContentResolver!.Query(doc, [DocumentsContract.Document.ColumnDisplayName], null, null, null);
            return c is not null && c.MoveToFirst() ? c.GetString(0) : null;
        }
        catch (Exception) { return null; }
    }

    /// <summary>The GIFs in the folder and its subfolders, newest first. Throws when keeb can't read it.</summary>
    public static List<Gif> List(Context context, string tree)
    {
        var uri = AUri.Parse(tree)!;
        var resolver = context.ContentResolver!;
        var found = new List<Gif>();
        var folders = new Queue<string>([DocumentsContract.GetTreeDocumentId(uri)!]);
        string[] columns = [DocumentsContract.Document.ColumnDocumentId, DocumentsContract.Document.ColumnMimeType,
            DocumentsContract.Document.ColumnDisplayName, DocumentsContract.Document.ColumnLastModified];
        int visited = 0;
        while (folders.Count > 0 && found.Count < Limit && visited++ < 200)
        {
            var children = DocumentsContract.BuildChildDocumentsUriUsingTree(uri, folders.Dequeue())!;
            using var c = resolver.Query(children, columns, null, null, null);
            if (c is null) continue;
            while (c.MoveToNext() && found.Count < Limit)
            {
                string id = c.GetString(0) ?? "", mime = c.GetString(1) ?? "", name = c.GetString(2) ?? "";
                if (mime == DocumentsContract.Document.MimeTypeDir) { if (!name.StartsWith('.')) folders.Enqueue(id); continue; }
                if (mime == "image/gif" || name.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
                    found.Add(new Gif(DocumentsContract.BuildDocumentUriUsingTree(uri, id)!, name, c.IsNull(3) ? 0 : c.GetLong(3)));
            }
        }
        found.Sort((a, b) => b.Modified.CompareTo(a.Modified));
        return found;
    }

    /// <summary>
    /// A copy of one of the folder's GIFs in keeb's cache, to hand to an app: apps get read access to keeb's own files,
    /// never to the folder. Copies older than a day are cleared out as new ones are made.
    /// </summary>
    public static string CopyToCache(Context context, Gif gif)
    {
        var dir = Path.Combine(context.CacheDir!.AbsolutePath, "gifs", "folder");
        Directory.CreateDirectory(dir);
        var name = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{gif.Uri}|{gif.Modified}")))[..16] + ".gif";
        var path = Path.Combine(dir, name);
        if (File.Exists(path)) return path;
        foreach (var old in new DirectoryInfo(dir).EnumerateFiles().Where(f => f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1)))
            try { old.Delete(); } catch (IOException) { }
        using (var input = context.ContentResolver!.OpenInputStream(gif.Uri) ?? throw new IOException("can't open the GIF"))
        using (var output = File.Create(path + ".part"))
            input.CopyTo(output);
        File.Move(path + ".part", path, true);
        return path;
    }
}
