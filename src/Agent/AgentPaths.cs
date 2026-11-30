namespace PaPack.Agent;

static class AgentPaths
{
    public static string Watch(IConfiguration configuration)
    {
        var configured = configuration["WATCH_PATH"];
        var path = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(Directory.GetCurrentDirectory(), "data", "inbox")
            : configured;
        return Path.GetFullPath(path);
    }

    public static string Beside(string watch, string folder)
    {
        var parent = Path.GetDirectoryName(watch.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return Path.Combine(string.IsNullOrEmpty(parent) ? watch : parent, folder);
    }
}
