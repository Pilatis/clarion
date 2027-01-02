#!/usr/bin/env python3
"""Monta a página do Clarion em artifacts/site.

Copia a pasta site/ e preenche versão, link, tamanho, data e SHA-256 com a última versão
publicada nas Releases do GitHub. Assim o botão de baixar aponta direto para o instalador e a
página não depende da API do GitHub quando alguém a abre.

Trechos entre <!--se-nova--> e <!--senao--> só aparecem quando a última versão já tem o que está
na seção de novidades; entre <!--senao--> e <!--fim-->, enquanto ela não tem.
"""
import json
import os
import re
import shutil
import urllib.request
from datetime import datetime, timedelta, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
OUTPUT = ROOT / "artifacts" / "site"
REPOSITORY = "Pilatis/clarion"
SITE_URL = "https://pilatis.github.io/clarion/"
LAST_WITHOUT_NEWS = (0, 2, 0)
BRASILIA = timezone(timedelta(hours=-3))
MONTHS = ("janeiro fevereiro março abril maio junho julho agosto setembro outubro novembro dezembro").split()


def latest_release() -> dict:
    request = urllib.request.Request(
        f"https://api.github.com/repos/{REPOSITORY}/releases/latest",
        headers={"Accept": "application/vnd.github+json", "User-Agent": "clarion-site"},
    )
    if token := os.environ.get("GH_TOKEN"):
        request.add_header("Authorization", f"Bearer {token}")
    with urllib.request.urlopen(request, timeout=30) as response:
        return json.load(response)


def page_values(release: dict) -> dict[str, str]:
    installer = next(a for a in release["assets"] if re.fullmatch(r"Clarion-Setup-[\w.]+\.exe", a["name"]))
    algorithm, _, digest = (installer.get("digest") or "").partition(":")
    if algorithm != "sha256" or not digest:
        raise SystemExit("A versão publicada não tem a impressão digital SHA-256.")
    published = datetime.fromisoformat(release["published_at"].replace("Z", "+00:00")).astimezone(BRASILIA)
    return {
        "VERSION": release["tag_name"].removeprefix("v"),
        "DOWNLOAD_URL": installer["browser_download_url"],
        "RELEASE_URL": release["html_url"],
        "FILE_NAME": installer["name"],
        "SIZE_MB": str(round(installer["size"] / 1024**2)),
        "SHA256": digest.upper(),
        "DATE": f"{published.day} de {MONTHS[published.month - 1]} de {published.year}",
        "SITE_URL": SITE_URL,
    }


def render(template: str, values: dict[str, str]) -> str:
    version = tuple(int(part) for part in re.findall(r"\d+", values["VERSION"])[:3])
    has_news = version > LAST_WITHOUT_NEWS
    page = re.sub(r"<!--se-nova-->(.*?)<!--senao-->(.*?)<!--fim-->", lambda m: m[1 if has_news else 2], template, flags=re.S)
    return re.sub(r"\{\{(\w+)\}\}", lambda m: values[m[1]], page)


def main() -> None:
    values = page_values(latest_release())
    shutil.rmtree(OUTPUT, ignore_errors=True)
    shutil.copytree(ROOT / "site", OUTPUT)
    index = OUTPUT / "index.html"
    index.write_text(render(index.read_text("utf-8"), values), "utf-8")
    print(f"Página do Clarion {values['VERSION']} em {OUTPUT}")


if __name__ == "__main__":
    main()
