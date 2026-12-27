namespace MyDataAdministrator.IntegrationTests.Persistence;

/// <summary>Removes the folder of a test.</summary>
internal static class TestFolder
{
    /// <summary>Windows can hold a file of SQLite for a moment after the last connection closes: it tries again for up to two seconds.</summary>
    public static void Delete(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(path, recursive: true);
                return;
            }
            catch (Exception ex) when (attempt < 20 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }
}
