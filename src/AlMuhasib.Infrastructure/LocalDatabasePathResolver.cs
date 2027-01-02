using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace AlMuhasib.Infrastructure;

/// <summary>
/// Resolves LocalDB file paths next to the application, with fallback to LocalAppData.
/// Existing customer database files always win over an empty writable folder.
/// </summary>
public static class LocalDatabasePathResolver
{
    private static string? _configuredDataDirectory;

    public static string EnsureDataDirectory()
    {
        var existing = FindDirectoryWithDatabaseFiles();
        if (!string.IsNullOrWhiteSpace(existing))
            return existing;

        var configured = TryGetConfiguredDataDirectory();
        if (!string.IsNullOrWhiteSpace(configured) && TryCreateDirectory(configured))
            return configured;

        var appDataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
        if (TryCreateDirectory(appDataDir))
            return appDataDir;

        var fallback = GetLocalAppDataDirectory();
        Directory.CreateDirectory(fallback);
        return fallback;
    }

    public static string GetDatabaseFilePath(string databaseName)
    {
        var dataDir = EnsureDataDirectory();
        return Path.Combine(dataDir, $"{databaseName}.mdf");
    }

    public static string BuildLocalDbConnectionString(string databaseName)
    {
        var mdfPath = GetDatabaseFilePath(databaseName);
        if (!File.Exists(mdfPath) && CatalogExists(databaseName))
        {
            // Attach file is missing at the resolved folder, but LocalDB already has this catalog.
            // Connecting by name keeps the existing customer database instead of CREATE DATABASE (error 1801).
            return BuildCatalogConnectionString(databaseName);
        }

        var builder = new SqlConnectionStringBuilder
        {
            DataSource = @"(LocalDb)\MSSQLLocalDB",
            InitialCatalog = databaseName,
            AttachDBFilename = mdfPath,
            IntegratedSecurity = true,
            MultipleActiveResultSets = true,
            TrustServerCertificate = true
        };
        return builder.ConnectionString;
    }

    public static bool UsesLocalDb(string connectionString)
    {
        try
        {
            var builder = new SqlConnectionStringBuilder(connectionString);
            return builder.DataSource.Contains("localdb", StringComparison.OrdinalIgnoreCase)
                   || builder.DataSource.Contains("(LocalDb)", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool HasAttachDbFilename(string connectionString)
    {
        try
        {
            var builder = new SqlConnectionStringBuilder(connectionString);
            return !string.IsNullOrWhiteSpace(builder.AttachDBFilename);
        }
        catch
        {
            return false;
        }
    }

    private static string? FindDirectoryWithDatabaseFiles()
    {
        foreach (var directory in EnumerateCandidateDataDirectories())
        {
            try
            {
                if (Directory.Exists(directory)
                    && Directory.EnumerateFiles(directory, "*.mdf", SearchOption.TopDirectoryOnly).Any())
                {
                    return directory;
                }
            }
            catch
            {
                // Try the next known location.
            }
        }

        return null;
    }

    private static IEnumerable<string> EnumerateCandidateDataDirectories()
    {
        var configured = TryGetConfiguredDataDirectory();
        if (!string.IsNullOrWhiteSpace(configured))
            yield return configured;

        yield return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
        yield return GetLocalAppDataDirectory();

        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (!string.IsNullOrWhiteSpace(documents))
            yield return Path.Combine(documents, "قيد");
    }

    private static string GetLocalAppDataDirectory() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AlMuhasib",
            "Data");

    private static string BuildCatalogConnectionString(string databaseName)
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = @"(LocalDb)\MSSQLLocalDB",
            InitialCatalog = databaseName,
            IntegratedSecurity = true,
            MultipleActiveResultSets = true,
            TrustServerCertificate = true
        };
        return builder.ConnectionString;
    }

    private static bool CatalogExists(string databaseName)
    {
        try
        {
            var builder = new SqlConnectionStringBuilder
            {
                DataSource = @"(LocalDb)\MSSQLLocalDB",
                InitialCatalog = "master",
                IntegratedSecurity = true,
                TrustServerCertificate = true,
                ConnectTimeout = 5
            };

            using var connection = new SqlConnection(builder.ConnectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1 FROM sys.databases WHERE name = @name";
            command.Parameters.AddWithValue("@name", databaseName);
            return command.ExecuteScalar() is not null;
        }
        catch
        {
            return false;
        }
    }

    private static string? TryGetConfiguredDataDirectory()
    {
        if (_configuredDataDirectory is not null)
            return string.IsNullOrWhiteSpace(_configuredDataDirectory) ? null : _configuredDataDirectory;

        try
        {
            var settingsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");
            if (!File.Exists(settingsPath))
            {
                _configuredDataDirectory = string.Empty;
                return null;
            }

            using var stream = File.OpenRead(settingsPath);
            using var document = JsonDocument.Parse(stream);
            if (document.RootElement.TryGetProperty("Installation", out var installation)
                && installation.TryGetProperty("DataDirectory", out var dataDirectory))
            {
                var value = dataDirectory.GetString()?.Trim();
                if (string.IsNullOrWhiteSpace(value) || !IsValidDirectoryPath(value))
                {
                    _configuredDataDirectory = string.Empty;
                    return null;
                }

                _configuredDataDirectory = value;
                return value;
            }
        }
        catch
        {
            // Fall back to default resolution paths.
        }

        _configuredDataDirectory = string.Empty;
        return null;
    }

    private static bool IsValidDirectoryPath(string path)
    {
        try
        {
            if (path.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                return false;

            var segments = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            for (var i = 0; i < segments.Length; i++)
            {
                var segment = segments[i];
                if (string.IsNullOrEmpty(segment))
                    continue;

                // Drive roots such as "C:" contain ':' which is invalid in a file name but valid here.
                if (i == 0 && segment.Length == 2 && char.IsLetter(segment[0]) && segment[1] == ':')
                    continue;

                if (segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    return false;
            }

            _ = Path.GetFullPath(path);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryCreateDirectory(string path)
    {
        try
        {
            if (!IsValidDirectoryPath(path))
                return false;

            Directory.CreateDirectory(path);
            var testFile = Path.Combine(path, $".write-test-{Guid.NewGuid():N}");
            File.WriteAllText(testFile, "ok");
            File.Delete(testFile);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
