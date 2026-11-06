#!/usr/bin/env bash
set +x
set +a
set -euo pipefail
umask 077

eetRuntimeRoot="${XDG_RUNTIME_DIR:?Brak XDG_RUNTIME_DIR}"
eetRuntimeDir="$eetRuntimeRoot/easy-expense-tracker"
eetPasswordFile="$eetRuntimeDir/data-protection-password"
eetPfxFile="$HOME/EasyExpenseTracker-Private/data-protection/wrapping-cert.pfx"

if [[ ! -O "$eetRuntimeRoot" ||
      "$(stat -c '%a' "$eetRuntimeRoot")" != 700 ||
      "$(findmnt -n -o FSTYPE -T "$eetRuntimeRoot")" != tmpfs ||
      -L "$eetRuntimeDir" ]]; then
    printf '%s\n' 'Nieprawidlowy katalog sesji: wymagane wlasciciel, 700 i tmpfs.' >&2
    exit 1
fi

mkdir -p -m 700 "$eetRuntimeDir"
chmod 700 "$eetRuntimeDir"

unset eetPfxPassword
IFS= read -r -s -p 'Haslo PFX Data Protection: ' eetPfxPassword
printf '\n'

if [[ -z "$eetPfxPassword" ]]; then
    printf '%s\n' 'Haslo jest puste.' >&2
    exit 1
fi

builtin printf '%s' "$eetPfxPassword" |
    openssl pkcs12 -in "$eetPfxFile" -noout -passin stdin
	
	eetTempFile="$(mktemp "$eetRuntimeDir/pfx-password.XXXXXX")"
trap 'rm -f -- "$eetTempFile"' EXIT

builtin printf '%s' "$eetPfxPassword" > "$eetTempFile"
unset eetPfxPassword
mv -T -- "$eetTempFile" "$eetPasswordFile"

printf '%s\n' 'Haslo PFX przygotowane dla Ridera.'
