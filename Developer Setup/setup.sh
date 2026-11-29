#!/usr/bin/env bash

set -euo pipefail

# Keep in sync with .github/workflows/tests.yml
CLANG_FORMAT_VERSION="21.1.8"

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

case "$(uname -s)" in
    Linux*)                OS="linux" ;;
    MINGW*|MSYS*|CYGWIN*)  OS="windows" ;;
    *)
        echo "Unsupported OS: $(uname -s). Only Linux and Windows are supported." >&2
        exit 1
        ;;
esac

SUDO=""
if [ "$OS" = "linux" ] && [ "$(id -u)" -ne 0 ]; then
    SUDO="sudo"
fi


# ---------- Enable git hooks ----------
echo "[4/4] Enabling git hooks (commit message check)..."
git config core.hooksPath .githooks
chmod +x .githooks/* 2>/dev/null || true

echo
echo "Done."
echo "Make sure the 'C/C++' extension (ms-vscode.cpptools) is installed in VS Code."