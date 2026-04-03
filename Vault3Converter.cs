using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Vault3ToMarkdown;

internal sealed class ConverterOptions
{
    public bool ForceUnencrypted { get; init; }
    public bool ClearOutputDirectory { get; init; }
    public bool IncludeRootNode { get; init; }
    public bool IncludeMetadata { get; init; } = true;
    public bool CopyImages { get; init; } = true;
    public bool PrefixSiblingNames { get; init; }
    public bool LeafNodesAsFilesInParent { get; init; } = true;
    public Action<string>? Log { get; init; }
}

internal sealed class Vault3Converter
{
    private Action<string> _log = _ => { };
    private ConverterOptions _options = new();

    public void Convert(string sqliteFilePath, string outputFolder, string? password, ConverterOptions? options = null)
    {
        _options = options ?? new ConverterOptions();
        _log = _options.Log ?? (_ => { });

        _log($"Dateinamen-Praefixe / Filename prefixes: {(_options.PrefixSiblingNames ? "ON" : "OFF")}");
        _log($"Blattknoten als Datei im Elternordner / Leaf nodes as files in parent: {(_options.LeafNodesAsFilesInParent ? "ON" : "OFF")}");

        if (!File.Exists(sqliteFilePath))
        {
            throw new FileNotFoundException("Datei nicht gefunden / File not found.", sqliteFilePath);
        }

        if (_options.ClearOutputDirectory && Directory.Exists(outputFolder))
        {
            ClearDirectory(outputFolder);
            _log($"Zielordner geleert / Output folder cleared: {outputFolder}");
        }

        Directory.CreateDirectory(outputFolder);

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = sqliteFilePath,
            Mode = SqliteOpenMode.ReadOnly
        }.ToString();

        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        if (!TableExists(connection, "OutlineItem"))
        {
            throw new InvalidOperationException("Tabelle 'OutlineItem' wurde nicht gefunden / Table 'OutlineItem' not found.");
        }

        var documentVersion = TryGetVaultInfoValue(connection, "DocumentVersion") ?? "1.3";
        if (TryGetVaultInfoValue(connection, "DocumentVersion") is null)
        {
            _log("Hinweis / Note: DocumentVersion fehlt / missing. Es wird 1.3 angenommen / assuming 1.3.");
        }

        var encryptedFlag = TryGetVaultInfoValue(connection, "Encrypted");
        var detectedEncrypted = string.Equals(encryptedFlag ?? "0", "1", StringComparison.Ordinal);
        var isEncrypted = _options.ForceUnencrypted ? false : detectedEncrypted;

        _log($"Version: {documentVersion}");
        _log($"Verschluesselt (detektiert) / Encrypted (detected): {detectedEncrypted}");

        if (_options.ForceUnencrypted && detectedEncrypted)
        {
            _log("Hinweis / Note: '--force-unencrypted' ist aktiv / enabled. Entschluesselung wird uebersprungen / decryption is skipped.");
        }

        if (isEncrypted && string.IsNullOrEmpty(password))
        {
            throw new InvalidOperationException("Die Datei ist verschluesselt, aber es wurde kein Passwort angegeben / File is encrypted, but no password was provided.");
        }

        if (!isEncrypted && !string.IsNullOrEmpty(password))
        {
            _log("Hinweis / Note: Passwort wurde angegeben, die Datei ist aber unverschluesselt / Password provided, but file is not encrypted.");
        }

        var crypto = isEncrypted ? VaultCrypto.Create(documentVersion, password!) : null;

        if (isEncrypted)
        {
            ValidatePassword(connection, crypto!);
            _log("Passwortpruefung erfolgreich / Password check successful.");
        }

        var items = LoadOutlineItems(connection, isEncrypted, crypto);
        if (items.Count == 0)
        {
            throw new InvalidOperationException("Keine OutlineItem-Daten gefunden / No OutlineItem data found.");
        }

        _log($"Knoten geladen / Nodes loaded: {items.Count}");

        var root = BuildTree(items);
        ExportTree(root, outputFolder, sqliteFilePath);
    }

    private static void ClearDirectory(string path)
    {
        var directory = new DirectoryInfo(path);

        foreach (var file in directory.GetFiles())
        {
            file.IsReadOnly = false;
            file.Delete();
        }

        foreach (var subDirectory in directory.GetDirectories())
        {
            subDirectory.Delete(recursive: true);
        }
    }

    private static bool TableExists(SqliteConnection connection, string tableName)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name=$name";
        cmd.Parameters.AddWithValue("$name", tableName);

        var result = cmd.ExecuteScalar();
        return result is not null and not DBNull;
    }

    private static string? TryGetVaultInfoValue(SqliteConnection connection, string name)
    {
        if (!TableExists(connection, "VaultDocumentInfo"))
        {
            return null;
        }

        try
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT Value FROM VaultDocumentInfo WHERE Name = $name";
            cmd.Parameters.AddWithValue("$name", name);

            var result = cmd.ExecuteScalar();
            return result is null or DBNull
                ? null
                : System.Convert.ToString(result, CultureInfo.InvariantCulture);
        }
        catch (SqliteException)
        {
            return null;
        }
    }

    private static List<OutlineItemRecord> LoadOutlineItems(
        SqliteConnection connection,
        bool isEncrypted,
        VaultCrypto? crypto)
    {
        var items = new List<OutlineItemRecord>();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM OutlineItem";
        using var reader = cmd.ExecuteReader();

        var columnOrdinals = BuildColumnOrdinalMap(reader);
        EnsureRequiredColumns(columnOrdinals, ["ID", "ParentID", "Title", "Text"]);

        while (reader.Read())
        {
            var id = ReadInt32(reader, columnOrdinals, "ID");
            var parentId = ReadInt32(reader, columnOrdinals, "ParentID");

            var titleRaw = ReadString(reader, columnOrdinals, "Title") ?? string.Empty;
            var titleSalt = ReadString(reader, columnOrdinals, "TitleSalt");
            var titleIv = ReadString(reader, columnOrdinals, "TitleIV");

            var textRaw = ReadString(reader, columnOrdinals, "Text") ?? string.Empty;
            var textSalt = ReadString(reader, columnOrdinals, "TextSalt");
            var textIv = ReadString(reader, columnOrdinals, "TextIV");

            var fontList = ReadString(reader, columnOrdinals, "FontList");
            var red = ReadInt32OrDefault(reader, columnOrdinals, "Red", 0);
            var green = ReadInt32OrDefault(reader, columnOrdinals, "Green", 0);
            var blue = ReadInt32OrDefault(reader, columnOrdinals, "Blue", 0);
            var photoPath = ReadString(reader, columnOrdinals, "PhotoPath");
            var allowScaling = ReadInt32OrDefault(reader, columnOrdinals, "AllowScaling", 1) == 1;
            var sortOrder = ReadInt32OrDefault(reader, columnOrdinals, "SortOrder", 0);

            string title;
            string text;

            if (isEncrypted)
            {
                if (crypto is null)
                {
                    throw new InvalidOperationException("Crypto-Kontext fehlt / Crypto context missing.");
                }

                title = crypto.DecryptString(titleRaw, titleSalt, titleIv);
                text = crypto.DecryptString(textRaw, textSalt, textIv);
            }
            else
            {
                title = titleRaw;
                text = textRaw;
            }

            items.Add(new OutlineItemRecord
            {
                Id = id,
                ParentId = parentId,
                Title = title,
                Text = text,
                FontList = fontList,
                Red = red,
                Green = green,
                Blue = blue,
                PhotoPath = photoPath,
                AllowScaling = allowScaling,
                SortOrder = sortOrder
            });
        }

        return items;
    }

    private static Dictionary<string, int> BuildColumnOrdinalMap(SqliteDataReader reader)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < reader.FieldCount; i++)
        {
            map[reader.GetName(i)] = i;
        }

        return map;
    }

    private static void EnsureRequiredColumns(
        Dictionary<string, int> columnOrdinals,
        IReadOnlyCollection<string> requiredColumns)
    {
        var missing = requiredColumns.Where(c => !columnOrdinals.ContainsKey(c)).ToArray();
        if (missing.Length > 0)
        {
            throw new InvalidOperationException(
                $"OutlineItem hat nicht alle benoetigten Spalten / missing required columns: {string.Join(", ", missing)}");
        }
    }

    private static string? ReadString(
        SqliteDataReader reader,
        Dictionary<string, int> columnOrdinals,
        string column)
    {
        if (!columnOrdinals.TryGetValue(column, out var ordinal) || reader.IsDBNull(ordinal))
        {
            return null;
        }

        return reader.GetString(ordinal);
    }

    private static int ReadInt32(
        SqliteDataReader reader,
        Dictionary<string, int> columnOrdinals,
        string column)
    {
        if (!columnOrdinals.TryGetValue(column, out var ordinal) || reader.IsDBNull(ordinal))
        {
            throw new InvalidOperationException($"Spalte '{column}' fehlt oder ist NULL / Column '{column}' is missing or NULL.");
        }

        return System.Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    private static int ReadInt32OrDefault(
        SqliteDataReader reader,
        Dictionary<string, int> columnOrdinals,
        string column,
        int defaultValue)
    {
        if (!columnOrdinals.TryGetValue(column, out var ordinal) || reader.IsDBNull(ordinal))
        {
            return defaultValue;
        }

        return System.Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    private OutlineNode BuildTree(List<OutlineItemRecord> items)
    {
        var nodes = items.ToDictionary(x => x.Id, x => new OutlineNode { Item = x });

        foreach (var node in nodes.Values)
        {
            if (node.Item.ParentId == node.Item.Id)
            {
                continue;
            }

            if (nodes.TryGetValue(node.Item.ParentId, out var parent))
            {
                parent.Children.Add(node);
            }
        }

        foreach (var node in nodes.Values)
        {
            node.Children.Sort(CompareBySortOrderThenId);
        }

        var roots = nodes.Values
            .Where(n => n.Item.ParentId == 0 || !nodes.ContainsKey(n.Item.ParentId) || n.Item.ParentId == n.Item.Id)
            .OrderBy(n => n.Item.SortOrder)
            .ThenBy(n => n.Item.Id)
            .ToList();

        if (roots.Count == 0)
        {
            throw new InvalidOperationException("Keine Root-Knoten gefunden / No root nodes found.");
        }

        if (roots.Count == 1)
        {
            return roots[0];
        }

        _log($"Warnung / Warning: {roots.Count} Root-Knoten gefunden / root nodes found. Es wird ein synthetischer Root erzeugt / creating synthetic root.");

        var syntheticRoot = new OutlineNode
        {
            Item = new OutlineItemRecord
            {
                Id = 0,
                ParentId = 0,
                Title = "VaultRoot",
                Text = string.Empty,
                SortOrder = 0,
                AllowScaling = true
            }
        };

        syntheticRoot.Children.AddRange(roots);
        return syntheticRoot;
    }

    private static int CompareBySortOrderThenId(OutlineNode a, OutlineNode b)
    {
        var cmp = a.Item.SortOrder.CompareTo(b.Item.SortOrder);
        return cmp != 0 ? cmp : a.Item.Id.CompareTo(b.Item.Id);
    }

    private void ValidatePassword(SqliteConnection connection, VaultCrypto crypto)
    {
        var cipherText = TryGetVaultInfoValue(connection, "Ciphertext")
            ?? throw new InvalidOperationException("Ciphertext fehlt / Ciphertext missing.");
        var saltB64 = TryGetVaultInfoValue(connection, "salt");
        var ivB64 = TryGetVaultInfoValue(connection, "iv");

        try
        {
            _ = crypto.DecryptString(cipherText, saltB64, ivB64);
        }
        catch (Exception ex) when (
            ex is CryptographicException or FormatException or InvalidOperationException)
        {
            throw new InvalidOperationException(
                "Passwort ist falsch oder das Dateiformat ist nicht kompatibel / Password is incorrect or file format is incompatible.",
                ex);
        }
    }

    private void ExportTree(OutlineNode root, string outputFolder, string sourceVaultPath)
    {
        var resourceFolder = Path.Combine(outputFolder, "_resources");
        if (_options.CopyImages)
        {
            Directory.CreateDirectory(resourceFolder);
        }

        if (_options.IncludeRootNode)
        {
            ExportNode(root, outputFolder, 0, resourceFolder, sourceVaultPath);
            return;
        }

        if (root.Children.Count == 0)
        {
            ExportNode(root, outputFolder, 0, resourceFolder, sourceVaultPath);
            return;
        }

        for (var i = 0; i < root.Children.Count; i++)
        {
            ExportNode(root.Children[i], outputFolder, i, resourceFolder, sourceVaultPath);
        }
    }

    private void ExportNode(OutlineNode node, string parentFolder, int siblingIndex, string resourceFolder, string sourceVaultPath)
    {
        var safeTitle = SanitizeFileName(string.IsNullOrWhiteSpace(node.Item.Title)
            ? $"Untitled_{node.Item.Id}"
            : node.Item.Title.Trim());

        var prefixedTitle = _options.PrefixSiblingNames
            ? $"{siblingIndex:D3}_{safeTitle}"
            : safeTitle;

        var hasChildren = node.Children.Count > 0;
        var flattenLeaf = _options.LeafNodesAsFilesInParent && !hasChildren;

        if (flattenLeaf)
        {
            var leafFilePath = GetUniqueFilePath(parentFolder, prefixedTitle, ".md");
            var leafMarkdown = BuildMarkdown(node.Item, siblingIndex, parentFolder, resourceFolder, sourceVaultPath);
            File.WriteAllText(leafFilePath, leafMarkdown, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return;
        }

        var nodeFolder = GetUniqueDirectoryPath(parentFolder, prefixedTitle);
        Directory.CreateDirectory(nodeFolder);

        // For non-leaf folders avoid index.md because Joplin uses file name as note title.
        var noteFilePath = GetUniqueFilePath(nodeFolder, safeTitle, ".md");
        var markdown = BuildMarkdown(node.Item, siblingIndex, nodeFolder, resourceFolder, sourceVaultPath);
        File.WriteAllText(noteFilePath, markdown, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        for (var i = 0; i < node.Children.Count; i++)
        {
            ExportNode(node.Children[i], nodeFolder, i, resourceFolder, sourceVaultPath);
        }
    }

    private static string GetUniqueDirectoryPath(string parentFolder, string directoryName)
    {
        for (var i = 0; i < 10_000; i++)
        {
            var suffix = i == 0 ? string.Empty : $" ({i + 1})";
            var candidate = Path.Combine(parentFolder, $"{directoryName}{suffix}");
            if (!Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new IOException($"Konnte keinen freien Ordnernamen erzeugen / Could not create unique directory name under '{parentFolder}'.");
    }

    private static string GetUniqueFilePath(string parentFolder, string fileBaseName, string extension)
    {
        for (var i = 0; i < 10_000; i++)
        {
            var suffix = i == 0 ? string.Empty : $" ({i + 1})";
            var candidate = Path.Combine(parentFolder, $"{fileBaseName}{suffix}{extension}");
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new IOException($"Konnte keinen freien Dateinamen erzeugen / Could not create unique file name under '{parentFolder}'.");
    }

    private string BuildMarkdown(
        OutlineItemRecord item,
        int siblingIndex,
        string nodeFolder,
        string resourceFolder,
        string sourceVaultPath)
    {
        var sb = new StringBuilder();

        var title = string.IsNullOrWhiteSpace(item.Title)
            ? $"Untitled_{item.Id}"
            : item.Title.Trim();

        if (_options.IncludeMetadata)
        {
            sb.Append(BuildFrontMatter(item, siblingIndex, title));
        }

        sb.AppendLine("# " + title);
        sb.AppendLine();

        if (!string.IsNullOrWhiteSpace(item.Text))
        {
            sb.AppendLine(item.Text.TrimEnd());
            sb.AppendLine();
        }

        if (_options.CopyImages)
        {
            var photoMarkdown = TryHandlePhoto(item, nodeFolder, resourceFolder, sourceVaultPath);
            if (!string.IsNullOrEmpty(photoMarkdown))
            {
                sb.AppendLine("---");
                sb.AppendLine();
                sb.AppendLine(photoMarkdown);
                sb.AppendLine();
            }
        }

        return sb.ToString();
    }

    private static string BuildFrontMatter(OutlineItemRecord item, int siblingIndex, string title)
    {
        var (createdUtc, updatedUtc) = DeriveFrontMatterDates(siblingIndex);

        var sb = new StringBuilder();
        sb.AppendLine("---");
        sb.AppendLine($"title: {ToYamlSingleQuoted(title)}");
        sb.AppendLine($"created: {FormatFrontMatterDate(createdUtc)}");
        sb.AppendLine($"updated: {FormatFrontMatterDate(updatedUtc)}");
        sb.AppendLine($"vault3_id: {item.Id}");
        sb.AppendLine($"vault3_parent_id: {item.ParentId}");
        sb.AppendLine($"vault3_sort_order: {item.SortOrder}");
        sb.AppendLine($"vault3_allow_scaling: {(item.AllowScaling ? 1 : 0)}");
        sb.AppendLine($"vault3_color_rgb: {ToYamlSingleQuoted($"{item.Red},{item.Green},{item.Blue}")}");

        if (!string.IsNullOrWhiteSpace(item.PhotoPath))
        {
            sb.AppendLine($"vault3_photo_path: {ToYamlSingleQuoted(item.PhotoPath)}");
        }

        if (!string.IsNullOrWhiteSpace(item.FontList))
        {
            sb.AppendLine($"vault3_font_list: {ToYamlSingleQuoted(item.FontList)}");
        }

        sb.AppendLine("---");
        sb.AppendLine();
        return sb.ToString();
    }

    private static (DateTimeOffset createdUtc, DateTimeOffset updatedUtc) DeriveFrontMatterDates(int siblingIndex)
    {
        if (siblingIndex < 0)
        {
            siblingIndex = 0;
        }

        // Deterministic and always in the past; first sibling (index 0) is the newest.
        var baseDate = new DateTimeOffset(2001, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var createdUtc = baseDate.AddMinutes(-siblingIndex);
        var updatedUtc = createdUtc.AddMinutes(1);
        return (createdUtc, updatedUtc);
    }

    private static string FormatFrontMatterDate(DateTimeOffset valueUtc)
    {
        return valueUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }

    private static string ToYamlSingleQuoted(string value)
    {
        return $"'{value.Replace("'", "''", StringComparison.Ordinal)}'";
    }

    private static string? TryHandlePhoto(
        OutlineItemRecord item,
        string nodeFolder,
        string resourceFolder,
        string sourceVaultPath)
    {
        if (string.IsNullOrWhiteSpace(item.PhotoPath))
        {
            return null;
        }

        try
        {
            var original = item.PhotoPath!;
            var resolved = ResolvePhotoPath(original, sourceVaultPath);

            if (resolved is null || !File.Exists(resolved))
            {
                return $"![Bild nicht gefunden / Image not found]({EscapeMarkdownUrl(original)})";
            }

            var ext = Path.GetExtension(resolved);
            if (string.IsNullOrWhiteSpace(ext))
            {
                ext = ".bin";
            }

            var safeBase = SanitizeFileName(string.IsNullOrWhiteSpace(item.Title)
                ? $"item_{item.Id}"
                : item.Title);

            var baseFileName = $"{item.Id}_{safeBase}";
            var destination = GetUniqueDestinationPath(resourceFolder, baseFileName, ext, resolved);

            if (!File.Exists(destination))
            {
                File.Copy(resolved, destination, overwrite: false);
            }

            var relative = Path.GetRelativePath(nodeFolder, destination).Replace('\\', '/');
            return $"![]({EscapeMarkdownUrl(relative)})";
        }
        catch (Exception ex)
        {
            return $"<!-- Bild konnte nicht verarbeitet werden / Image could not be processed: {ex.Message} -->";
        }
    }

    private static string GetUniqueDestinationPath(
        string resourceFolder,
        string baseFileName,
        string extension,
        string sourcePath)
    {
        for (var i = 0; i < 10_000; i++)
        {
            var suffix = i == 0 ? string.Empty : $"_{i:D2}";
            var candidate = Path.Combine(resourceFolder, $"{baseFileName}{suffix}{extension}");

            if (!File.Exists(candidate))
            {
                return candidate;
            }

            if (PathsLikelySameFile(sourcePath, candidate))
            {
                return candidate;
            }
        }

        throw new IOException($"Konnte keinen freien Dateinamen erzeugen / Could not create unique file name in '{resourceFolder}'.");
    }

    private static bool PathsLikelySameFile(string sourcePath, string destinationPath)
    {
        var sourceInfo = new FileInfo(sourcePath);
        var destInfo = new FileInfo(destinationPath);
        return sourceInfo.Exists && destInfo.Exists && sourceInfo.Length == destInfo.Length;
    }

    private static string? ResolvePhotoPath(string storedPhotoPath, string sourceVaultPath)
    {
        if (string.IsNullOrWhiteSpace(storedPhotoPath))
        {
            return null;
        }

        if (Uri.TryCreate(storedPhotoPath, UriKind.Absolute, out var uri)
            && uri.IsFile
            && !string.IsNullOrWhiteSpace(uri.LocalPath))
        {
            return uri.LocalPath;
        }

        if (Path.IsPathRooted(storedPhotoPath))
        {
            return storedPhotoPath;
        }

        var vaultDir = Path.GetDirectoryName(sourceVaultPath);
        if (string.IsNullOrWhiteSpace(vaultDir))
        {
            return null;
        }

        return Path.GetFullPath(Path.Combine(vaultDir, storedPhotoPath));
    }

    private static string EscapeMarkdownUrl(string url)
    {
        return url.Replace(" ", "%20", StringComparison.Ordinal);
    }

    private static readonly HashSet<string> ReservedFileNames =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    ];

    private static string SanitizeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(value.Length);

        foreach (var ch in value)
        {
            sb.Append(invalid.Contains(ch) ? '_' : ch);
        }

        var result = sb.ToString().Trim();

        while (result.EndsWith(".", StringComparison.Ordinal) || result.EndsWith(" ", StringComparison.Ordinal))
        {
            result = result[..^1];
        }

        if (string.IsNullOrWhiteSpace(result))
        {
            result = "Untitled";
        }

        if (ReservedFileNames.Contains(result))
        {
            result = "_" + result;
        }

        const int maxLength = 80;
        if (result.Length > maxLength)
        {
            result = result[..maxLength];
        }

        return result;
    }
}

internal sealed class VaultCrypto
{
    private readonly string _documentVersion;
    private readonly string _password;

    private VaultCrypto(string documentVersion, string password)
    {
        _documentVersion = documentVersion;
        _password = password;
    }

    public static VaultCrypto Create(string documentVersion, string password)
    {
        return new VaultCrypto(documentVersion, password);
    }

    public string DecryptString(string cipherTextBase64, string? saltBase64, string? ivBase64)
    {
        if (cipherTextBase64 is null)
        {
            return string.Empty;
        }

        var cipherBytes = Convert.FromBase64String(cipherTextBase64);

        var plainBytes = _documentVersion switch
        {
            "1.3" => DecryptV13(cipherBytes, saltBase64, ivBase64),
            "1.2" => DecryptV11V12(cipherBytes),
            "1.1" => DecryptV11V12(cipherBytes),
            "1.0" => throw new NotSupportedException(
                "Vault 3 Dokumentversion 1.0 ist in diesem Tool nicht implementiert / Vault 3 document version 1.0 is not implemented in this tool."),
            _ => throw new NotSupportedException($"Nicht unterstuetzte Dokumentversion / Unsupported document version: {_documentVersion}")
        };

        return Encoding.UTF8.GetString(plainBytes);
    }

    private byte[] DecryptV13(byte[] cipherBytes, string? saltBase64, string? ivBase64)
    {
        if (string.IsNullOrWhiteSpace(saltBase64))
        {
            throw new InvalidOperationException("Fuer Version 1.3 fehlt Salt / Salt is missing for version 1.3.");
        }

        if (string.IsNullOrWhiteSpace(ivBase64))
        {
            throw new InvalidOperationException("Fuer Version 1.3 fehlt IV / IV is missing for version 1.3.");
        }

        var salt = Convert.FromBase64String(saltBase64);
        var iv = Convert.FromBase64String(ivBase64);

        var key = Rfc2898DeriveBytes.Pbkdf2(
            password: _password,
            salt: salt,
            iterations: 1000,
            hashAlgorithm: HashAlgorithmName.SHA256,
            outputLength: 32);

        using var aes = Aes.Create();
        aes.KeySize = 256;
        aes.Key = key;
        aes.IV = iv;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;

        using var decryptor = aes.CreateDecryptor();
        return decryptor.TransformFinalBlock(cipherBytes, 0, cipherBytes.Length);
    }

    private byte[] DecryptV11V12(byte[] cipherBytes)
    {
        using var sha512 = SHA512.Create();
        var digest = sha512.ComputeHash(Encoding.UTF8.GetBytes(_password));

        var key = new byte[16];
        Array.Copy(digest, key, key.Length);

        using var aes = Aes.Create();
        aes.KeySize = 128;
        aes.Key = key;
        aes.Mode = CipherMode.ECB;
        aes.Padding = PaddingMode.PKCS7;

        using var decryptor = aes.CreateDecryptor();
        return decryptor.TransformFinalBlock(cipherBytes, 0, cipherBytes.Length);
    }
}

internal sealed class OutlineItemRecord
{
    public int Id { get; init; }
    public int ParentId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Text { get; init; } = string.Empty;
    public string? FontList { get; init; }
    public int Red { get; init; }
    public int Green { get; init; }
    public int Blue { get; init; }
    public string? PhotoPath { get; init; }
    public bool AllowScaling { get; init; }
    public int SortOrder { get; init; }
}

internal sealed class OutlineNode
{
    public required OutlineItemRecord Item { get; init; }
    public List<OutlineNode> Children { get; } = [];
}
