#!/usr/bin/env python3
"""Refresh the homepage's download section from published GitHub release JSON (gh api --paginate --slurp)."""
import json
import re
import sys
from html import escape
from pathlib import Path
from urllib.parse import quote

from release_assets import REPO

HOME = Path(__file__).resolve().parents[1] / "docs/index.html"
START = "<!-- BEGIN RELEASE DOWNLOADS -->"
END = "<!-- END RELEASE DOWNLOADS -->"


def packages(release):
    version = release["tag_name"].removeprefix("v")
    rpm = version.replace("-", "~")
    groups = {
        "Windows": [
            ("x64 installer (.exe)", f"ToucanSetup-{version}.exe"),
            ("x64 portable (.zip)", f"Toucan-{version}-portable-x64.zip"),
        ],
        "macOS": [
            ("Apple silicon (.dmg)", f"Toucan-{version}-osx-arm64.dmg"),
            ("Intel (.dmg)", f"Toucan-{version}-osx-x64.dmg"),
        ],
        "Linux": [
            ("x64 · Debian / Ubuntu (.deb)", f"toucan_{version}_amd64.deb"),
            ("ARM64 · Debian / Ubuntu (.deb)", f"toucan_{version}_arm64.deb"),
            ("x64 · Fedora / openSUSE (.rpm)", f"toucan-{rpm}-1.x86_64.rpm"),
            ("ARM64 · Fedora / openSUSE (.rpm)", f"toucan-{rpm}-1.aarch64.rpm"),
            ("x64 · Portable (.tar.gz)", f"Toucan-{version}-linux-x64.tar.gz"),
            ("ARM64 · Portable (.tar.gz)", f"Toucan-{version}-linux-arm64.tar.gz"),
        ],
    }
    available = {
        asset["name"] for asset in release["assets"]
        if asset["state"] == "uploaded" and asset["size"] > 0
    }
    base = f'{REPO}/releases/download/{quote(release["tag_name"], safe="")}/'
    result = {}
    for platform, candidates in groups.items():
        links = []
        for label, name in candidates:
            # GitHub normalizes tildes in uploaded RPM filenames to periods.
            uploaded = name if name in available else name.replace("~", ".")
            if uploaded in available:
                links.append((label, base + quote(uploaded)))
        result[platform] = links
    return result


def render(pages):
    candidates = [
        release for page in pages for release in page
        if not release["draft"] and release["published_at"]
        and re.fullmatch(r"v\d+\.\d+\.\d+(?:-[\w.-]+)?", release["tag_name"])
    ]
    candidates.sort(key=lambda release: release["published_at"], reverse=True)
    available = [(release, packages(release)) for release in candidates]
    available = [(release, groups) for release, groups in available if any(groups.values())]
    if not available:
        return (
            '<p class="download-status">No published desktop packages are currently available. '
            f'<a href="{REPO}/releases">Browse releases on GitHub</a>.</p>'
        )
    # Prefer a packaged stable release; while the project is in preview, use the newest packaged candidate.
    release, groups = next(
        ((release, groups) for release, groups in available if not release["prerelease"]),
        available[0],
    )
    version = release["tag_name"].removeprefix("v")
    release_url = f'{REPO}/releases/tag/{quote(release["tag_name"], safe="")}'
    channel = "Pre-release" if release["prerelease"] else "Stable"
    lines = [
        (f'<div class="download-status"><strong>Toucan {escape(version)}</strong> <span class="chip {"warn" if release["prerelease"] else "ok"}">{channel}</span> '
         f'<a href="{release_url}">Release notes and checksums</a></div>'),
    ]
    if release["prerelease"]:
        lines.append('<p class="download-note">This is a preview build. Try it on a version-controlled project and report any issues you encounter.</p>')
    elif available[0][0]["prerelease"]:
        latest = available[0][0]
        lines.append(f'<p class="download-note">Want to try the latest preview? <a href="{REPO}/releases/tag/{quote(latest["tag_name"], safe="")}">{escape(latest["tag_name"])}</a>.</p>')
    lines.append('<div class="download-grid">')
    descriptions = {
        "Windows": "Windows 10 or later · 64-bit",
        "macOS": "Choose the chip in About This Mac.",
        "Linux": "Choose a package for your distribution and CPU.",
    }
    for platform, links in groups.items():
        lines.extend([
            '<article class="download-card">',
            f'<h3>{platform}</h3><p>{descriptions[platform]}</p>',
            '<ul class="package-links">',
        ])
        if platform == "Linux":
            # Keep distro choices together so both architectures can be compared at a glance.
            for distribution in ("Debian / Ubuntu (.deb)", "Fedora / openSUSE (.rpm)", "Portable (.tar.gz)"):
                choices = [
                    (label.split(" · ", 1)[0], url) for label, url in links
                    if label.endswith(distribution)
                ]
                if not choices:
                    continue
                lines.append(f'<li class="package-kind"><span>{escape(distribution)}</span><div>')
                for arch, url in choices:
                    lines.append(f'<a href="{url}" aria-label="{escape(distribution)} {arch}">{arch}</a>')
                lines.append("</div></li>")
        else:
            for label, url in links:
                lines.append(f'<li><a href="{url}">{escape(label)}</a></li>')
        if not links:
            lines.append(f'<li>Unavailable in this release. <a href="{REPO}/releases">Browse other releases</a>.</li>')
        lines.append("</ul>")
        if platform == "Windows":
            lines.append('<p class="package-hint">The installer works per user. For the portable build, extract the ZIP and run Toucan.exe.</p>')
        elif platform == "macOS":
            lines.append('<p class="package-hint">Open the DMG and drag Toucan to Applications. Select Apple silicon for an M-series chip.</p>')
        lines.extend([
            f'<a class="platform-install" href="install.html#{platform.lower()}">Installation instructions →</a>',
            '</article>',
        ])
    lines.append('</div>')
    return "\n".join(lines)


def main():
    pages = json.load(sys.stdin)
    text = HOME.read_text(encoding="utf-8")
    before, marker, tail = text.partition(START)
    _, closing, after = tail.partition(END)
    if not marker or not closing:
        raise ValueError("Download section markers missing from homepage")
    HOME.write_text(before + START + "\n" + render(pages) + "\n" + END + after, encoding="utf-8")


if __name__ == "__main__":
    main()
