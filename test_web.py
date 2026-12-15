"""Run browser filter tests with a temporary demo database and Node.js."""
import json
from pathlib import Path
import subprocess
import tempfile

from core import Hub


def main():
    root = Path(__file__).resolve().parent
    with tempfile.TemporaryDirectory() as tmp:
        hub = Hub(Path(tmp), demo=True)
        try:
            for path in sorted((root / "samples").glob("*.md")):
                hub.add(path.read_bytes())
            subprocess.run(["node", str(root / "test_ui.js")],
                           input=json.dumps(hub.state()).encode(), check=True)
        finally:
            hub.db.close()


if __name__ == "__main__":
    main()
