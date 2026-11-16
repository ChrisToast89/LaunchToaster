using System.Reflection;

namespace LaunchToaster;

static class AppInfo
{
    /// <summary>Version from Directory.Build.props, without the build-metadata suffix.</summary>
    public static string Version
    {
        get
        {
            var info = typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
            int plus = info.IndexOf('+');
            return plus >= 0 ? info[..plus] : info;
        }
    }
}
