using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using Toucan.Core.Updates;

namespace Toucan.Avalonia.Services;

/// <summary>Only packaged builds can queue a verified update. A cancelled quit never launches the waiter.</summary>
internal sealed record UpdateInstaller(string Kind, string Root)
{
    internal string? Failure { get; private set; }

    internal static string ProgressText((long Bytes, long? Total) value)
    {
        var done = value.Bytes / 1048576d;
        return value.Total is long total ? $"{done:F1} / {total / 1048576d:F1} MiB" : $"{done:F1} MiB";
    }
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

    internal async Task<bool> QueueAsync(string? version, IProgress<(long Bytes, long? Total)> progress, CancellationToken ct)
    {
        if (Interlocked.Exchange(ref s_busy, 1) != 0) return false;
        Failure = null;
        DirectoryInfo? cache = null;
        try
        {
            if (Ready || !ReleaseVersion.TryParse(UpdateService.CurrentVersion, out var current) ||
                !ReleaseVersion.TryParse(version, out var target) || Package(target.ToString(), RuntimeInformation.ProcessArchitecture) is not { } name)
                return false;
            cache = Directory.CreateTempSubdirectory("toucan-update-");
            var file = Path.Combine(cache.FullName, name);
            AppLogging.Info("Toucan.Update", $"Downloading {name}.");
            var hash = await UpdateDownload.DownloadAsync(current, target, name, file, progress, ct);
            ct.ThrowIfCancellationRequested();
            s_pending = Waiter(file, Convert.ToHexString(hash));
            s_pending.Environment["UPDATE_TO"] = target.ToString();
            AppLogging.Info("Toucan.Update", $"Verified {name} for installation on exit.");
            return true;
        }
        catch (Exception ex)
        {
            Failure = ex switch
            {
                OperationCanceledException => Locales.Loc.T("Download cancelled."),
                TimeoutException => Locales.Loc.T("No update data arrived for 60 seconds."),
                NotSupportedException => Locales.Loc.T("Update redirect refused. Open the release page to update manually."),
                HttpRequestException => Locales.Loc.T("Could not reach the update server."),
                System.Security.Cryptography.CryptographicException => Locales.Loc.T("The update signature is invalid."),
                InvalidDataException => Locales.Loc.T("The update size or checksum is invalid."),
                IOException or UnauthorizedAccessException => Locales.Loc.T("Could not save the update. Check free space and permissions."),
                _ => Locales.Loc.T("Update download or verification failed.")
            };
            if (!ct.IsCancellationRequested) AppLogging.Handled("Toucan.Update", "Cannot stage update.", ex);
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

    internal static string? RestartProject { get; set; }

    internal static bool AnotherCopy()
    {
        using var current = Process.GetCurrentProcess();
        var processes = Process.GetProcessesByName(current.ProcessName);
        try
        {
            foreach (var process in processes)
            {
                if (process.Id == Environment.ProcessId) continue;
                try { if (process.MainModule?.FileName == Environment.ProcessPath) return true; }
                catch (InvalidOperationException) { /* The copy already exited. */ }
                catch (System.ComponentModel.Win32Exception) { return true; }
            }
            return false;
        }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    internal static void ApplyOnExit()
    {
        if (s_pending is not { } start) return;
        var to = start.Environment["UPDATE_TO"]!;
        var kind = start.Environment["UPDATE_KIND"]!;
        try
        {
            var step = Detect() is null ? "failed" : AnotherCopy() ? "skipped" : "started";
            UpdateResult.Begin(UpdateResult.Location, UpdateService.CurrentVersion, to, kind, step);
            if (step != "started")
            {
                AppLogging.Warn("Toucan.Update", $"Installation {step}.");
                File.Delete(start.Environment["UPDATE_FILE"]!);
                return;
            }
            start.Environment["UPDATE_RESULT"] = UpdateResult.Location;
            start.Environment["UPDATE_RESTART"] = RestartProject is null ? "0" : "1";
            start.Environment["UPDATE_PROJECT"] = RestartProject ?? string.Empty;
            AppLogging.Info("Toucan.Update", $"Starting installation of {to}.");
            Process.Start(start)?.Dispose();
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
        root=$UPDATE_ROOT
        file=$UPDATE_FILE
        exe=Toucan
        if [ "$UPDATE_KIND" = macos-app ]; then exe=Contents/MacOS/Toucan; fi
        record() { if [ -n "${UPDATE_RESULT:-}" ]; then printf '%s=%s\n' "$1" "$2" >> "$UPDATE_RESULT"; fi; }
        finish() {
            status=$?
            trap - EXIT
            set +e
            if [ "${mounted:-0}" = 1 ]; then hdiutil detach "$stage/mount"; fi
            if [ "$status" = 0 ]; then record step done; else record code "$status"; record step failed; fi
            rm -f "$file"
            case "$file" in */toucan-update-*/*) rmdir "${file%/*}" 2>/dev/null || : ;; esac
            if [ "${UPDATE_RESTART:-0}" = 1 ] && [ -x "$root/$exe" ]; then
                cd "$root"
                if [ -n "${UPDATE_PROJECT:-}" ]; then "$root/$exe" "$UPDATE_PROJECT" </dev/null >/dev/null 2>&1 &
                else "$root/$exe" </dev/null >/dev/null 2>&1 &
                fi
            fi
            exit "$status"
        }
        trap finish EXIT
        record pid "$$"
        while kill -0 "$UPDATE_PID" 2>/dev/null; do sleep 1; done
        record step verify
        if [ "$UPDATE_KIND" = macos-app ] || ! command -v sha256sum >/dev/null; then
            digest=$(shasum -a 256 < "$file")
        else
            digest=$(sha256sum < "$file")
        fi
        [ "$(printf %s "${digest%% *}" | tr a-f A-F)" = "$UPDATE_HASH" ]
        record step unpack
        stage=$(mktemp -d "$root.update-XXXXXXXX")
        touch "$stage/.toucan-stage"
        record stage "$stage"
        if [ "$UPDATE_KIND" = macos-app ]; then
            mkdir "$stage/mount"
            hdiutil attach -readonly -nobrowse -mountpoint "$stage/mount" "$file"
            mounted=1
            ditto "$stage/mount/Toucan.app" "$stage/new.app"
            hdiutil detach "$stage/mount"
            mounted=0
            new="$stage/new.app"
            codesign --verify --deep --strict "$new"
            exe=Contents/MacOS/Toucan
        else
            new="$stage/new"
            mkdir "$new"
            tar -xzf "$file" -C "$new"
            exe=Toucan
        fi
        record step preflight
        "$new/$exe" --self-check
        record step replace
        mv "$root" "$stage/previous"
        if ! mv "$new" "$root" || ! "$root/$exe" --self-check; then
            if [ -e "$root" ]; then mv "$root" "$stage/failed"; fi
            mv "$stage/previous" "$root"
            exit 1
        fi
        """;

    private const string Windows = """
        $ErrorActionPreference = 'Stop'
        function Record($name, $value) {
            [IO.File]::AppendAllText($env:UPDATE_RESULT, "$name=$value`n", [Text.UTF8Encoding]::new($false))
        }
        function Test-Toucan($dir) {
            $check = Start-Process -FilePath (Join-Path $dir 'Toucan.exe') -ArgumentList '--self-check' -Wait -PassThru
            if ($check.ExitCode -ne 0) { throw 'Self-check failed' }
        }
        $file = $env:UPDATE_FILE
        $root = $env:UPDATE_ROOT
        $result = 'failed'
        try {
            Record pid $PID
            $parent = Get-Process -Id $env:UPDATE_PID -ErrorAction SilentlyContinue
            if ($parent) { $parent.WaitForExit() }
            Record step verify
            if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $env:UPDATE_HASH) { throw 'Checksum mismatch' }
            if ($env:UPDATE_KIND -eq 'windows-installer') {
                Record step setup
                $setup = Start-Process -FilePath $file -ArgumentList ('/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOCLOSEAPPLICATIONS /CURRENTUSER /DIR="' + $root + '"') -Wait -PassThru
                if ($setup.ExitCode -ne 0) { throw 'Setup failed' }
                Record step check
                Test-Toucan $root
            } else {
                Record step unpack
                $stage = $root + '.update-' + [guid]::NewGuid()
                [IO.Directory]::CreateDirectory($stage) | Out-Null
                [IO.File]::WriteAllText((Join-Path $stage '.toucan-stage'), '')
                Record stage $stage
                $new = Join-Path $stage 'new'
                $old = Join-Path $stage 'previous'
                Expand-Archive -LiteralPath $file -DestinationPath $new
                Record step preflight
                Test-Toucan $new
                Record step replace
                [IO.Directory]::Move($root, $old)
                try {
                    [IO.Directory]::Move($new, $root)
                    Test-Toucan $root
                } catch {
                    if ([IO.Directory]::Exists($root)) { [IO.Directory]::Move($root, (Join-Path $stage 'failed')) }
                    [IO.Directory]::Move($old, $root)
                    throw
                }
            }
            $result = 'done'
        } finally {
            Record step $result
            Remove-Item -LiteralPath $file -ErrorAction SilentlyContinue
            Set-Location -LiteralPath ([IO.Path]::GetTempPath())
            try { [IO.Directory]::Delete([IO.Path]::GetDirectoryName($file)) } catch { }
            if ($env:UPDATE_RESTART -eq '1') {
                $exe = Join-Path $root 'Toucan.exe'
                if ($env:UPDATE_PROJECT) { Start-Process -FilePath $exe -WorkingDirectory $root -ArgumentList ('"' + $env:UPDATE_PROJECT + '"') }
                else { Start-Process -FilePath $exe -WorkingDirectory $root }
            }
        }
        """;
}
