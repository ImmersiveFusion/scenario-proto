#!/usr/bin/env bash
# Copyright 2026 ImmersiveFusion
# SPDX-License-Identifier: Apache-2.0
#
# Fails when the copies the quickstart job runs have drifted from README.md:
# the C# program (quick start step 4) and the YAML scenario in the
# copy-and-paste example. Before the README has a quick start (it arrives
# with the docs pull request), it says so and passes.
#
# Usage: check-readme.sh <repo root>
set -euo pipefail

root="$1"
readme="$root/README.md"
here="$root/.github/quickstart"

if ! grep -q '^## Quick start$' "$readme"; then
  echo "README.md has no '## Quick start' section yet; nothing to compare."
  exit 0
fi

# Step 4: the csharp block, indented three spaces inside the numbered list.
awk '/^   ```csharp$/{f=1;next} f&&/^   ```$/{f=0} f{sub(/^   /,""); print}' "$readme" > "$RUNNER_TEMP/readme-Program.cs"
if ! diff -u "$here/Program.cs" "$RUNNER_TEMP/readme-Program.cs"; then
  echo "::error::README quick start step 4: the program differs from .github/quickstart/Program.cs. Update the copy."
  exit 1
fi

# Copy-and-paste example: the heredoc body.
awk "/^cat > scenario.yaml <<'EOF'\$/{f=1;next} /^EOF\$/{f=0} f" "$readme" > "$RUNNER_TEMP/readme-scenario.yaml"
if ! diff -u "$here/scenario.yaml" "$RUNNER_TEMP/readme-scenario.yaml"; then
  echo "::error::README copy-and-paste example: the YAML differs from .github/quickstart/scenario.yaml. Update the copy."
  exit 1
fi

echo "The quickstart copies match README.md."
