using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using Toucan.Avalonia.Services;
using Xunit;

namespace Toucan.Avalonia.Tests;

public sealed class UpdateInstallerTests
{
    [Fact]
    public void PortableFolderWithUnrelatedFilesIsNeverReplaced()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var list = Path.Combine(dir.FullName, "install-files");
            File.WriteAllText(list, "Toucan");
            File.WriteAllText(Path.Combine(dir.FullName, "Toucan"), "app");
            Assert.True(UpdateInstaller.DedicatedFolder(dir.FullName));
            File.WriteAllText(Path.Combine(dir.FullName, "project.tproj"), "mine");
            Assert.False(UpdateInstaller.DedicatedFolder(dir.FullName));
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData("success")]
    [InlineData("tampered")]
    [InlineData("preflight")]
    [InlineData("rollback")]
    public async Task TarballUpdatePreservesWorkingCopyOnFailure(string scenario)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Requires a Unix shell.");
        if (OperatingSystem.IsWindows()) return;
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var root = dir.CreateSubdirectory("Toucan folder $test").FullName;
            var original = Path.Combine(root, "original");
            File.WriteAllText(original, "old");
            var payload = dir.CreateSubdirectory("payload").FullName;
            var app = Path.Combine(payload, "Toucan");
            var check = scenario switch
            {
                "preflight" => "exit 1",
                "rollback" => """[ "$0" != "$UPDATE_ROOT/Toucan" ]""",
                _ => "exit 0"
            };
            File.WriteAllText(app, "#!/bin/sh\n" + check + "\n");
            File.SetUnixFileMode(app, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            var archive = Path.Combine(dir.FullName, "package.tar.gz");
            using (var gzip = new GZipStream(File.Create(archive), CompressionLevel.Fastest))
                TarFile.CreateFromDirectory(payload, gzip, false);
            var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(archive)));
            var start = new ProcessStartInfo("/bin/sh")
            {
                ArgumentList = { "-c", UpdateInstaller.Unix },
                Environment =
                {
                    ["UPDATE_PID"] = "9999999",
                    ["UPDATE_ROOT"] = root,
                    ["UPDATE_KIND"] = "linux-tarball",
                    ["UPDATE_FILE"] = archive,
                    ["UPDATE_HASH"] = scenario == "tampered" ? "invalid" : hash
                }
            };
            using var process = Process.Start(start)!;
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.Equal(scenario == "success", process.ExitCode == 0);
            Assert.Equal(scenario != "success", File.Exists(original));
            if (scenario == "rollback") Assert.Single(Directory.GetDirectories(dir.FullName, "*.update-*"),
                path => Directory.Exists(Path.Combine(path, "failed")));
        }
        finally { dir.Delete(true); }
    }
}
