#!/bin/sh
# SMART-XR pre-push hook. Install with:
#   powershell -ExecutionPolicy Bypass -File tools/check-local.ps1 -InstallHook
#
# Warns when a pushed commit carries no "Checks-Tree:" trailer (or git note
# under refs/notes/checks) that matches its tree, i.e. when
# tools/check-local.ps1 has not been run on exactly this content.
# Does not block, unless SMARTXR_CHECKS_STRICT=1.

zero=0000000000000000000000000000000000000000
missing=0

while read -r local_ref local_sha remote_ref remote_sha; do
    case "$local_sha" in
        "$zero"|"") continue ;;   # branch deletion
    esac
    case "$local_ref" in
        refs/tags/*|refs/notes/*) continue ;;
    esac
    tree=$(git rev-parse "$local_sha^{tree}" 2>/dev/null) || continue
    labels=$( { git log -1 --format=%B "$local_sha" | git interpret-trailers --parse; \
                git notes --ref=checks show "$local_sha" 2>/dev/null; } )
    if printf '%s\n' "$labels" | grep -q "^Checks-Tree: $tree\$"; then
        checks=$(printf '%s\n' "$labels" | grep '^Checks:' | tail -n 1)
        echo "pre-push: $(git rev-parse --short "$local_sha") checked locally. $checks"
    else
        missing=1
        echo "pre-push: WARNING: $(git rev-parse --short "$local_sha") ($local_ref) has no Checks-Tree matching its tree $tree."
    fi
done

if [ "$missing" = 1 ]; then
    echo "pre-push: run  powershell -ExecutionPolicy Bypass -File tools/check-local.ps1 -Unity EditMode,PlayMode -Amend"
    if [ "${SMARTXR_CHECKS_STRICT:-0}" = 1 ]; then
        echo "pre-push: SMARTXR_CHECKS_STRICT=1, push stopped."
        exit 1
    fi
fi
exit 0
