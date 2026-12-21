"""File keywords for the Robot Framework suites: an isolated copy of the repository data, snapshots
of a folder tree, and checks on how a saved mapping file is written."""

import hashlib
import json
import shutil
import tempfile
import time
import urllib.request

import requests
from pathlib import Path

from robot.api.deco import keyword, library

DATA_FOLDERS = ("mappings", "schemas", "samples")


@library(scope="GLOBAL", auto_keywords=False)
class ConverterFiles:
    def __init__(self, repository_root: str):
        self.repo = Path(repository_root).resolve()

    @keyword
    def create_isolated_root(self) -> str:
        """Copies mappings/, schemas/ and samples/ to a new temporary folder and returns its path.
        The API under test is started with CONVERTER_ROOT set to it, so no test writes to the
        repository."""
        root = Path(tempfile.mkdtemp(prefix="converter-robot-"))
        for folder in DATA_FOLDERS:
            shutil.copytree(self.repo / folder, root / folder)
        return str(root)

    @keyword
    def restore_mappings(self, root: str) -> None:
        """Puts the isolated mappings/ back to the repository's version."""
        target = Path(root) / "mappings"
        shutil.rmtree(target)
        # Plain copy, not copy2: restored files get a new last-write time, as a hand edit would.
        shutil.copytree(self.repo / "mappings", target, copy_function=shutil.copy)

    @keyword
    def remove_isolated_root(self, root: str) -> None:
        if root and Path(root).name.startswith("converter-robot-"):
            shutil.rmtree(root, ignore_errors=True)

    @keyword
    def snapshot_tree(self, root: str) -> dict:
        """Relative path to SHA-256 of every file under root."""
        base = Path(root)
        return {
            str(p.relative_to(base)): hashlib.sha256(p.read_bytes()).hexdigest()
            for p in sorted(base.rglob("*"))
            if p.is_file()
        }

    @keyword
    def snapshot_data(self, root: str) -> dict:
        """Snapshot of mappings/, schemas/ and samples/ under root: the data the API may write."""
        snapshot = {}
        for folder in DATA_FOLDERS:
            snapshot.update({f"{folder}/{k}": v for k, v in self.snapshot_tree(str(Path(root) / folder)).items()})
        return snapshot

    @keyword
    def trees_should_be_equal(self, before: dict, after: dict) -> None:
        added = sorted(set(after) - set(before))
        removed = sorted(set(before) - set(after))
        changed = sorted(k for k in set(before) & set(after) if before[k] != after[k])
        if added or removed or changed:
            raise AssertionError(f"Files changed. Added: {added}; removed: {removed}; changed: {changed}")

    @keyword
    def json_files_should_be_equal(self, text_a: str, text_b: str) -> None:
        """Compares two JSON texts by value, ignoring layout."""
        if json.loads(text_a) != json.loads(text_b):
            raise AssertionError(f"JSON differs:\n{text_a}\n---\n{text_b}")

    @keyword
    def file_should_be_indented_by_two_spaces(self, path: str) -> None:
        """Every indented line uses a multiple of two spaces, no tabs, and the first level is two."""
        lines = Path(path).read_text(encoding="utf-8").splitlines()
        indents = []
        for number, line in enumerate(lines, 1):
            if "\t" in line[: len(line) - len(line.lstrip())]:
                raise AssertionError(f"Line {number} is indented with a tab: {line!r}")
            indent = len(line) - len(line.lstrip(" "))
            if indent % 2:
                raise AssertionError(f"Line {number} has an odd indent of {indent}: {line!r}")
            if indent:
                indents.append(indent)
        if not indents or min(indents) != 2:
            raise AssertionError(f"Expected the first indent level to be two spaces; got {sorted(set(indents))}")

    @keyword
    def no_temporary_files_should_remain(self, folder: str) -> None:
        left = [str(p) for p in Path(folder).rglob("*.tmp")]
        if left:
            raise AssertionError(f"Temporary files remain: {left}")

    @keyword
    def wait_until_url_responds(self, url: str, timeout: str = "180") -> None:
        """Polls url until it answers with a 2xx status, or fails after timeout seconds."""
        deadline = time.monotonic() + float(timeout)
        last = "no response"
        while time.monotonic() < deadline:
            try:
                with urllib.request.urlopen(url, timeout=5) as response:
                    if 200 <= response.status < 300:
                        return
                    last = f"status {response.status}"
            except Exception as error:  # still starting
                last = str(error)
            time.sleep(1)
        raise AssertionError(f"{url} did not respond within {timeout} s: {last}")

    @keyword
    def post_chunked(self, url: str, size: int, chunk: int = 8192) -> dict:
        """POSTs size bytes as a chunked body (Transfer-Encoding: chunked, no Content-Length) and
        returns {status, body}. RequestsLibrary cannot log a body without a length, so this sends it
        with requests directly."""
        size, chunk = int(size), int(chunk)

        def chunks():
            sent = 0
            while sent < size:
                part = min(chunk, size - sent)
                sent += part
                yield b"x" * part

        response = requests.post(url, data=chunks(), headers={"Content-Type": "application/json"}, timeout=60)
        if "Content-Length" in response.request.headers:
            raise AssertionError("The request was not sent chunked.")
        try:
            body = response.json()
        except ValueError:
            body = response.text
        return {"status": response.status_code, "body": body}
