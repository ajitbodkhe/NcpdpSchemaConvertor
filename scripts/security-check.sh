#!/usr/bin/env bash
# Runs every local security check. Exits non-zero if any check fails.
#   ./scripts/security-check.sh
# Checks needing a tool that isn't installed are skipped with an install hint
# (set STRICT=1 to make a missing tool a failure, e.g. in CI).
set -uo pipefail
cd "$(dirname "$0")/.."

failed=()
skipped=()
step() { printf '\n\033[1m== %s\033[0m\n' "$1"; }
run() { local name="$1"; shift; if "$@"; then echo "PASS: $name"; else echo "FAIL: $name"; failed+=("$name"); fi; }
need() {
  command -v "$1" >/dev/null 2>&1 && return 0
  echo "SKIP: $1 not installed ($2)"; skipped+=("$1"); return 1
}

step "1/5 .NET security analyzers + NuGet audit (dotnet build)"
run "dotnet build" dotnet build NcpdpSchemaConvertor.sln --nologo -v:q

step "2/5 Vulnerable NuGet packages, direct and transitive"
nuget_check() {
  local out; out=$(dotnet list NcpdpSchemaConvertor.sln package --vulnerable --include-transitive 2>&1) || { echo "$out"; return 1; }
  echo "$out" | grep -E "has the following vulnerable|>" && return 1
  echo "No vulnerable NuGet packages."
}
run "nuget vulnerable" nuget_check

step "3/5 Vulnerable npm packages (web)"
run "npm audit" npm --prefix web audit --audit-level=high

step "4/5 Insecure code patterns (Semgrep)"
if need semgrep "brew install semgrep"; then
  semgrep_configs=(--config p/csharp --config p/typescript --config p/react --config p/secrets --config .semgrep/rules.yml)
  # ERROR and WARNING findings fail the check.
  run "semgrep" semgrep scan --metrics=off --error --quiet --severity ERROR --severity WARNING "${semgrep_configs[@]}"
  # INFO findings are reminders to review, not failures.
  echo "-- Semgrep notes (informational, do not fail the check):"
  semgrep scan --metrics=off --quiet --severity INFO "${semgrep_configs[@]}" || true
fi

step "5/5 Committed secrets (Gitleaks)"
if need gitleaks "brew install gitleaks"; then
  run "gitleaks" gitleaks git --no-banner --redact --config .gitleaks.toml .
fi

echo
[ ${#skipped[@]} -gt 0 ] && echo "Skipped (not installed): ${skipped[*]}"
if [ ${#failed[@]} -gt 0 ]; then echo "SECURITY CHECK FAILED: ${failed[*]}"; exit 1; fi
if [ "${STRICT:-0}" = 1 ] && [ ${#skipped[@]} -gt 0 ]; then echo "SECURITY CHECK FAILED: STRICT=1 and tools missing"; exit 1; fi
echo "All security checks passed."
