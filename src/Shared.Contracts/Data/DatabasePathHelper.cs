namespace Shared.Contracts.Data;

public static class DatabasePathHelper
{
    /// <summary>
    /// Chuẩn hóa chuỗi kết nối SQLite để TripApi và MatchingWorker luôn trỏ về cùng 1 file DB
    /// ngay cả khi chạy từ thư mục gốc solution hoặc thư mục project con.
    /// </summary>
    public static string ResolveSqliteConnectionString(string connectionString)
    {
        const string prefix = "Data Source=";
        if (!connectionString.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return connectionString;
        }

        var dataSource = connectionString[prefix.Length..].Trim().TrimEnd(';');
        if (Path.IsPathRooted(dataSource))
        {
            return connectionString;
        }

        var solutionRoot = FindSolutionRoot(Directory.GetCurrentDirectory())
                           ?? FindSolutionRoot(AppContext.BaseDirectory)
                           ?? Directory.GetCurrentDirectory();

        var fullPath = Path.GetFullPath(Path.Combine(solutionRoot, dataSource));
        return $"Data Source={fullPath}";
    }

    private static string? FindSolutionRoot(string startDir)
    {
        var dir = new DirectoryInfo(startDir);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "RideHailingSystem.slnx")) ||
                File.Exists(Path.Combine(dir.FullName, "RideHailingSystem.sln")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        return null;
    }
}
