using System.Text.RegularExpressions;

namespace NAPS2.Tools.Project.Releasing;

public class SetVersionCommand : ICommand<SetVersionOptions>
{
    public int Run(SetVersionOptions opts)
    {
        var versionName = opts.VersionName!;
        if (!Regex.IsMatch(versionName, @"[1-9][0-9]*\.[0-9]+(\.[0-9]+|b[1-9][0-9]*)"))
        {
            throw new Exception("Invalid version format, expected X.Y.Z or X.YbZ");
        }
        var versionNumber = versionName.Replace("b", ".");

        Output.Info($"Setting version to {versionName} ({versionNumber})");

        var versionTargets = Path.Combine(Paths.Setup, "targets", "VersionTargets.targets");
        ReplaceInFile(
            versionTargets,
            @"<Version>.*</Version>",
            $"<Version>{versionNumber}</Version>");
        ReplaceInFile(
            versionTargets,
            @"<VersionName>.*</VersionName>",
            $"<VersionName>{versionName}</VersionName>");

        var macProj = Path.Combine(Paths.SolutionRoot, "NAPS2.App.Mac", "Info.plist");
        ReplaceInFile(
            macProj,
            @"(<key>CFBundleShortVersionString</key>\r?\n    <string>).*(</string>)",
            $"${{1}}{versionNumber}${{2}}");

        var metaInfo = Path.Combine(Paths.SetupLinux, "com.naps2.Naps2.metainfo.xml");
        if (!File.ReadAllText(metaInfo).Contains($"<release version=\"{versionName}\""))
        {
            var date = DateTime.Now.ToString("yyyy-MM-dd");
            var type = versionName.Contains('b') ? " type=\"development\"" : "";
            ReplaceInFile(
                metaInfo,
                @"(<releases>(\r?\n))([ \t]*)",
                $"${{1}}${{3}}<release version=\"{versionName}\" date=\"{date}\"{type}/>${{2}}${{3}}");
        }

        Output.OperationEnd("Version set.");
        return 0;
    }

    private void ReplaceInFile(string path, string pattern, string replacement)
    {
        var text = File.ReadAllText(path);
        if (!Regex.IsMatch(text, pattern))
        {
            throw new Exception($"Could not find match for '{pattern}' in '{Path.GetFileName(path)}'");
        }
        text = Regex.Replace(text, pattern, replacement);
        File.WriteAllText(path, text);
    }
}