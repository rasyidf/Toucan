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

    [Fact]
    public void ResultWaitsForLiveProcessAndCleanupRejectsUnrelatedPaths()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(dir.FullName, "update-result");
            var install = new UpdateInstaller("linux-tarball", dir.CreateSubdirectory("app").FullName);
            UpdateResult.Begin(path, "1.0.0", "1.0.1", install.Kind, "started");
            Assert.Null(UpdateResult.Take(path));
            File.AppendAllText(path, "step=skipped\n");
            var result = Assert.IsType<UpdateResult>(UpdateResult.Take(path));
            Assert.Equal("skipped", result.Step);
            Assert.Null(UpdateResult.Take(path));
            var other = dir.CreateSubdirectory("other.update-12345678");
            File.WriteAllText(Path.Combine(other.FullName, ".toucan-stage"), "");
            (result with { Stage = other.FullName, Step = "done" }).Clean(install, "1.0.1");
            Assert.True(Directory.Exists(other.FullName));
            var stage = dir.CreateSubdirectory("app.update-12345678");
            File.WriteAllText(Path.Combine(stage.FullName, ".toucan-stage"), "");
            stage.CreateSubdirectory("previous");
            (result with { Stage = stage.FullName, Step = "failed" }).Clean(install, "1.0.0");
            Assert.True(Directory.Exists(stage.FullName));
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
            var resultPath = Path.Combine(dir.FullName, "update-result");
            UpdateResult.Begin(resultPath, "1.0.0", "1.0.1", "linux-tarball", "started");
            var restarted = Path.Combine(dir.FullName, "restarted");
            var project = Path.Combine(dir.FullName, "project $example with spaces");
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
            const string launch = "#!/bin/sh\nif [ \"$1\" != --self-check ]; then printf %s \"$1\" > \"$RESTART_LOG\"; exit; fi\n";
            File.WriteAllText(app, launch + check + "\n");
            var oldApp = Path.Combine(root, "Toucan");
            File.WriteAllText(oldApp, launch);
            File.SetUnixFileMode(oldApp, UnixFileMode.UserRead | UnixFileMode.UserExecute);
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
                    ["UPDATE_RESTART"] = scenario == "preflight" ? "0" : "1",
                    ["UPDATE_PROJECT"] = project,
                    ["RESTART_LOG"] = restarted,
                    ["UPDATE_RESULT"] = resultPath,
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
            var result = Assert.IsType<UpdateResult>(UpdateResult.Take(resultPath));
            Assert.Equal(scenario == "success" ? "done" : "failed", result.Step);
            Assert.Equal(scenario switch { "tampered" => "verify", "rollback" => "replace", "preflight" => "preflight", _ => null }, result.FailedAt);
            if (scenario == "preflight") Assert.False(File.Exists(restarted));
            else
            {
                for (var i = 0; i < 100 && (!File.Exists(restarted) || File.ReadAllText(restarted) != project); i++)
                    await Task.Delay(20, TestContext.Current.CancellationToken);
                Assert.Equal(project, File.ReadAllText(restarted));
            }
            result.Clean(new UpdateInstaller("linux-tarball", root), scenario == "success" ? "1.0.1" : "1.0.0");
            Assert.Empty(Directory.GetDirectories(dir.FullName, "*.update-*"));
        }
        finally { dir.Delete(true); }
    }
}
