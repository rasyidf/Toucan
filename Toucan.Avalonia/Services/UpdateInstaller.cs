using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using Toucan.Core.Updates;

namespace Toucan.Avalonia.Services;

/// <summary>Only packaged builds can queue a verified update. A cancelled quit never launches the waiter.</summary>
internal sealed record UpdateInstaller(string Kind, string Root)
{
    private static readonly HttpClient s_http = new() { MaxResponseContentBufferSize = 1024 * 1024 };
    private static ProcessStartInfo? s_pending;
    private static int s_busy;

    internal static bool Ready => s_pending is not null;

    // A ZIP or tarball can be unpacked into Downloads or a project directory.
    // Only replace a dedicated installation with exactly the packaged top-level entries.
    internal static bool DedicatedFolder(string root)
    {
        var list = Path.Combine(root, "install-files");
        if (!File.Exists(list)) return false;
        var names = File.ReadAllLines(list).ToHashSet(StringComparer.Ordinal);
        names.Add("install-files");
        return names.SetEquals(Directory.EnumerateFileSystemEntries(root).Select(path => Path.GetFileName(path)));
    }

    internal static UpdateInstaller? Detect()
    {
        try
        {
            var bin = new DirectoryInfo(AppContext.BaseDirectory);
            var mac = OperatingSystem.IsMacOS();
            var root = mac ? bin.Parent?.Parent : bin;
            if (root?.Parent is null || root.LinkTarget is not null ||
                (mac && (bin.Name != "MacOS" || bin.Parent?.Name != "Contents" || root.Extension != ".app"))) return null;
            var marker = mac ? Path.Combine(bin.Parent!.FullName, "Resources", "install-kind") : Path.Combine(bin.FullName, "install-kind");
            if (!File.Exists(marker)) return null;
            var kind = File.ReadAllText(marker).Trim();
            if (!(mac && kind == "macos-app" || OperatingSystem.IsLinux() && kind == "linux-tarball" ||
                OperatingSystem.IsWindows() && kind is "windows-installer" or "windows-portable")) return null;
            if (kind is "linux-tarball" or "windows-portable" && !DedicatedFolder(root.FullName)) return null;
            var install = new UpdateInstaller(kind, Path.TrimEndingDirectorySeparator(root.FullName));
            if (install.Package("0", RuntimeInformation.ProcessArchitecture) is null) return null;
            var probe = kind == "windows-installer" ? root : root.Parent;
            using var test = new FileStream(Path.Combine(probe.FullName, Path.GetRandomFileName()), FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return install;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    internal string? Package(string version, Architecture arch) => (Kind, arch) switch
    {
        ("windows-installer", Architecture.X64) => $"ToucanSetup-{version}.exe",
        ("windows-portable", Architecture.X64) => $"Toucan-{version}-portable-x64.zip",
        ("macos-app", Architecture.X64 or Architecture.Arm64) => $"Toucan-{version}-osx-{(arch == Architecture.X64 ? "x64" : "arm64")}.dmg",
        ("linux-tarball", Architecture.X64 or Architecture.Arm64) => $"Toucan-{version}-linux-{(arch == Architecture.X64 ? "x64" : "arm64")}.tar.gz",
        _ => null
    };

    internal async Task<bool> QueueAsync(string? version, CancellationToken ct)
    {
        if (Interlocked.Exchange(ref s_busy, 1) != 0) return false;
        DirectoryInfo? cache = null;
        try
        {
            if (Ready || !ReleaseVersion.TryParse(UpdateService.CurrentVersion, out var current) ||
                !ReleaseVersion.TryParse(version, out var target) || Package(target.ToString(), RuntimeInformation.ProcessArchitecture) is not { } name)
                return false;
            cache = Directory.CreateTempSubdirectory("toucan-update-");
            var file = Path.Combine(cache.FullName, name);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMinutes(30));
            var hash = await UpdateDownload.DownloadAsync(s_http, current, target, name, file, timeout.Token);
            ct.ThrowIfCancellationRequested();
            s_pending = Waiter(file, Convert.ToHexString(hash));
            AppLogging.Info("Toucan.Update", $"Verified {name} for installation on exit.");
            return true;
        }
        catch (Exception ex)
        {
            AppLogging.Handled("Toucan.Update", "Cannot stage update.", ex);
            return false;
        }
        finally
        {
            Interlocked.Exchange(ref s_busy, 0);
            if (cache is not null && !Ready)
            {
                try { cache.Delete(true); }
                catch (Exception ex) { AppLogging.Handled("Toucan.Update", "Cannot remove update cache.", ex); }
            }
        }
    }

    internal static void ApplyOnExit()
    {
        if (s_pending is not { } start) return;
        try
        {
            using var other = Process.GetProcessesByName("Toucan").FirstOrDefault(p =>
                p.Id != Environment.ProcessId && p.MainModule?.FileName == Environment.ProcessPath);
            if (Detect() is null) AppLogging.Warn("Toucan.Update", "Install folder changed. Skipping install.");
            else if (other is null) Process.Start(start)?.Dispose();
            else AppLogging.Warn("Toucan.Update", "Another Toucan is running. Skipping install.");
        }
        catch (Exception ex) { AppLogging.Handled("Toucan.Update", "Cannot start update.", ex); }
    }

    private ProcessStartInfo Waiter(string file, string hash)
    {
        var windows = OperatingSystem.IsWindows();
        var start = new ProcessStartInfo(windows
            ? Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe") : "/bin/sh")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(file)!
        };
        start.Environment["UPDATE_PID"] = Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        start.Environment["UPDATE_FILE"] = file;
        start.Environment["UPDATE_HASH"] = hash;
        start.Environment["UPDATE_ROOT"] = Root;
        start.Environment["UPDATE_KIND"] = Kind;
        if (windows)
        {
            start.ArgumentList.Add("-NoProfile");
            start.ArgumentList.Add("-NonInteractive");
            start.ArgumentList.Add("-EncodedCommand");
            start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(Windows)));
        }
        else
        {
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add(Unix);
        }
        return start;
    }

    internal const string Unix = """
        set -eu
        PATH=/usr/bin:/bin:/usr/sbin:/sbin
        while kill -0 "$UPDATE_PID" 2>/dev/null; do sleep 1; done
        root=$UPDATE_ROOT
        file=$UPDATE_FILE
        if [ "$UPDATE_KIND" = macos-app ] || ! command -v sha256sum >/dev/null; then
            digest=$(shasum -a 256 < "$file")
        else
            digest=$(sha256sum < "$file")
        fi
        [ "$(printf %s "${digest%% *}" | tr a-f A-F)" = "$UPDATE_HASH" ]
        stage=$(mktemp -d "$root.update-XXXXXXXX")
        if [ "$UPDATE_KIND" = macos-app ]; then
            mkdir "$stage/mount"
            hdiutil attach -readonly -nobrowse -mountpoint "$stage/mount" "$file"
            trap 'hdiutil detach "$stage/mount"' EXIT
            ditto "$stage/mount/Toucan.app" "$stage/new.app"
            hdiutil detach "$stage/mount"
            trap - EXIT
            new="$stage/new.app"
            codesign --verify --deep --strict "$new"
            exe=Contents/MacOS/Toucan
        else
            new="$stage/new"
            mkdir "$new"
            tar -xzf "$file" -C "$new"
            exe=Toucan
        fi
        "$new/$exe" --self-check
        mv "$root" "$stage/previous"
        if ! mv "$new" "$root" || ! "$root/$exe" --self-check; then
            if [ -e "$root" ]; then mv "$root" "$stage/failed"; fi
            mv "$stage/previous" "$root"
            exit 1
        fi
        rm -f "$file"
        """;

    private const string Windows = """
        $ErrorActionPreference = 'Stop'
        $parent = Get-Process -Id $env:UPDATE_PID -ErrorAction SilentlyContinue
        if ($parent) { $parent.WaitForExit() }
        $file = $env:UPDATE_FILE
        $root = $env:UPDATE_ROOT
        if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $env:UPDATE_HASH) { exit 1 }
        if ($env:UPDATE_KIND -eq 'windows-installer') {
            $setup = Start-Process -FilePath $file -ArgumentList ('/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOCLOSEAPPLICATIONS /CURRENTUSER /DIR="' + $root + '"') -Wait -PassThru
            exit $setup.ExitCode
        }
        $stage = $root + '.update-' + [guid]::NewGuid()
        $new = Join-Path $stage 'new'
        $old = Join-Path $stage 'previous'
        Expand-Archive -LiteralPath $file -DestinationPath $new
        function Test-Toucan($dir) {
            $check = Start-Process -FilePath (Join-Path $dir 'Toucan.exe') -ArgumentList '--self-check' -Wait -PassThru
            if ($check.ExitCode -ne 0) { throw 'Self-check failed' }
        }
        Test-Toucan $new
        [IO.Directory]::Move($root, $old)
        try {
            [IO.Directory]::Move($new, $root)
            Test-Toucan $root
        } catch {
            if ([IO.Directory]::Exists($root)) { [IO.Directory]::Move($root, (Join-Path $stage 'failed')) }
            [IO.Directory]::Move($old, $root)
            throw
        }
        Remove-Item -LiteralPath $file
        """;
}
