using System.Diagnostics;
using System.IO;
using System.Windows;

namespace UmaTrainingPlanner.Services;

/// <summary>アプリの再起動。</summary>
public interface IRestartService
{
    void Restart();
}

public sealed class WpfRestartService : IRestartService
{
    public void Restart()
    {
        if (Environment.ProcessPath is { } path)
        {
            var start = new ProcessStartInfo(path) { UseShellExecute = false };

            // dotnet で DLL を起動したときは、DLL を渡し直す。
            if (Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            {
                start.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
            }

            Process.Start(start);
        }

        Application.Current.Shutdown();
    }
}
