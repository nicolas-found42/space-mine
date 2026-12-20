"""MkDocs hooks for the Far Claim manual. Run from the checkout root."""

import json
import os
import re
from pathlib import Path

from bs4 import BeautifulSoup
from mkdocs.exceptions import PluginError

ROOT = Path(__file__).resolve().parents[1]
DESKTOP = ROOT / "src/FarClaim.Desktop"
SCENARIOS = ROOT / "tests/FarClaim.Scenarios"
URLS = ROOT / "docs/urls.txt"
addresses = set()
options = {}


def switches(path):
    code = re.sub(r"//.*", "", path.read_text())
    return set(re.findall(r'"(--[a-z][a-z-]*)"', code))


def on_pre_build(config):
    addresses.clear()
    options.clear()
    options["Desktop"] = switches(DESKTOP / "Program.cs")
    options["Scenario runner"] = (switches(SCENARIOS / "Program.cs") | switches(SCENARIOS / "SeedSoak.cs") |
                                  switches(SCENARIOS / "ScenarioRunner.cs"))
    options["Environment variables"] = {
        name for path in DESKTOP.rglob("*.cs")
        for name in re.findall(r'GetEnvironmentVariable\("(FAR_CLAIM_\w+)"\)', path.read_text())
    }
    project = (DESKTOP / "FarClaim.Desktop.csproj").read_text()
    options["Desktop"].update(re.findall(r'\$\((FarClaim\w+)\)', project))


def check_readme():
    readme = (ROOT / "README.md").read_text()
    for link in re.findall(r'\]\(([^)]+)\)', readme):
        if "://" in link:
            continue
        target, _, fragment = link.partition("#")
        if not (ROOT / target).exists():
            raise PluginError(f"README.md: missing {link}")
        if fragment:
            page = target.removeprefix("docs/").removesuffix(".md")
            if ("/" if page == "index" else f"/{page}/") + "#" + fragment not in addresses:
                raise PluginError(f"README.md: missing anchor in {link}")


def on_page_markdown(markdown, page, config, files):
    # Preserve repository-relative links on GitHub. Only rewrite destinations
    # outside the manual (source files and historical research) for Pages.
    def repository_link(match):
        link = match[1]
        path = (Path(page.file.abs_src_path).parent / link).resolve()
        if not path.is_relative_to(ROOT) or not path.exists():
            raise PluginError(f"{page.file.src_uri}: missing {link}")
        if path.is_relative_to(ROOT / "docs") and not path.is_relative_to(ROOT / "docs/research"):
            return match[0]
        kind = "tree" if path.is_dir() else "blob"
        return f']({config.extra["repository"]}/{kind}/main/{path.relative_to(ROOT)})'

    markdown = re.sub(r'\]\(((?:\.\./|research/)[^#)]*)\)', repository_link, markdown)
    if page.file.src_uri == "reference.md":
        # Python Markdown collapses the two leading dashes in option names.
        markdown = re.sub(r"^### (\S+)$", r"### \1 {#\1}", markdown, flags=re.M)
    return markdown


def check_entries(article):
    pending = {group: names.copy() for group, names in options.items()}
    for heading in article.select("h3"):
        # Both binaries expose --only. The desktop entry has a qualified anchor
        # so existing links to the scenario runner keep their original meaning.
        name = "--only" if heading["id"] == "desktop-only" else heading["id"]
        group = heading.find_previous("h2").contents[0]
        if group == "Desktop diagnostics":
            group = "Desktop"
        if name not in pending.get(group, set()):
            raise PluginError(f"Unknown or duplicate {group} entry: {name}")
        pending[group].remove(name)
        paragraph = heading.find_next_sibling()
        if not paragraph or paragraph.name != "p" or not paragraph.select_one('a[href*="learn/#"]'):
            raise PluginError(f"Missing Learn link for {name}")
    for group, missing in pending.items():
        if missing:
            raise PluginError(f"Missing {group} entries: {sorted(missing)}")


def on_page_content(html, page, config, files):
    article = BeautifulSoup(html, "html.parser")
    path = page.file.src_uri
    url = "/" + page.url
    addresses.add(url)
    for tag in article.select("h1, h2, h3, h4, h5, h6, a[id]"):
        addresses.add(url + "#" + tag["id"])
    if path == "reference.md":
        check_entries(article)
    elif not path.startswith("implementation/"):
        names = set.union(*options.values())
        for code in article.select("code"):
            name = code.get_text()
            anchors = (f"reference/#{name}",)
            if name == "--only":
                anchors += ("reference/#desktop-only",)
            if name in names and not code.parent.get("href", "").endswith(anchors):
                raise PluginError(f"{path}: link {name} to its reference entry")

    for block in article.select("pre"):
        if "language-sh" in block.parent.get("class", []):
            continue
        if path == "implementation/data-mods.md" and "language-json" in block.parent.get("class", []):
            scenario = (SCENARIOS / "DataModScenarios.cs").read_text()
            fixture = scenario.split('const string Json = """')[1].split('"""')[0]
            if json.loads(block.get_text()) == json.loads(fixture):
                continue
        raise PluginError(f"{path}: example needs a matching test fixture or a shell language marker")


def on_post_build(config):
    check_readme()
    old = set(URLS.read_text().splitlines()) if URLS.exists() else set()
    if removed := old - addresses:
        raise PluginError(f"Keep a forwarding page or anchor for {sorted(removed)}")
    if os.getenv("UPDATE_DOC_URLS") == "1":
        URLS.write_text("".join(url + "\n" for url in sorted(addresses)))
    elif addresses != old:
        raise PluginError("New URLs. Run UPDATE_DOC_URLS=1 python -m mkdocs build and commit docs/urls.txt")
