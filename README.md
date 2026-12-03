# EasyExpenseTracker — wersja demonstracyjna na Windows

EasyExpenseTracker importuje operacje bankowe z CSV, pokazuje wydatki według kategorii i pozwala zaplanować oszczędzanie na konkretny cel. [Scenariusz demonstracji](demo/Scenariusz.md) wykorzystuje sześć fikcyjnych operacji z [przykładowego wyciągu](demo/PlanListopad.csv).

## Czysta kopia i testy

Potrzebujesz Windows, Git, stabilnego SDK .NET 10 zgodnego z `global.json` i Docker Desktop z silnikiem Linux. Visual Studio jest opcjonalne.

W przygotowanej kopii możesz od razu przejść do testów. Aby odtworzyć kopię po utworzeniu tagu `v0.2.0-demo`, w PowerShellu otwartym w dotychczasowym repozytorium wykonaj:

```powershell
$source = (Get-Location).Path
$destination = Join-Path (Split-Path -Parent $source) 'EasyExpenseTracker-v0.2.0-demo'
git clone --branch v0.2.0-demo --single-branch -- $source $destination
if ($LASTEXITCODE -eq 0) { Set-Location -LiteralPath $destination }
```

Wybierz inną nazwę docelową, jeśli ten katalog już istnieje. Checkout tagu jest przeznaczony do uruchomienia demonstracji.

```powershell
dotnet --version
docker --context desktop-linux info --format 'OS={{.OSType}}'
dotnet test .\EasyExpenseTracker.slnx --configuration Release
```

W tej wersji oczekuj **27 testów jednostkowych i 19 integracyjnych**. Testy integracyjne tworzą tymczasowy PostgreSQL na porcie lokalnym i wykonują migracje. Testy HTTP stosują uprawnienia z `deploy/apply-permissions.sql` i logują się do bazy jako `eet_app`. Test planowania importuje ten sam fikcyjny CSV co scenariusz demonstracyjny.

## Uruchomienie aplikacji na przygotowanym komputerze

Do uruchomienia z lokalną bazą potrzebujesz wdrożonego stosu Swarm `easyexpensetracker` z PostgreSQL, ról `eet_owner`, `eet_app` i `eet_reader`, certyfikatu CA PostgreSQL oraz kontenera `eet-db-local-proxy` udostępniającego bazę pod `127.0.0.1:15432`. Stos używa zewnętrznych zasobów wskazanych w [stack.yml](deploy/stack.yml). Hasło `eet_app` jest zapisane jako plik DPAPI w profilu użytkownika Windows.

Sprawdź stan Swarm:

```powershell
docker --context desktop-linux info --format 'Swarm={{.Swarm.LocalNodeState}}'
```

Jeśli wynik to `Swarm=locked`, uruchom `docker --context desktop-linux swarm unlock` i podaj klucz w monicie Dockera. Następnie:

```powershell
docker --context desktop-linux stack services easyexpensetracker
docker --context desktop-linux start eet-db-local-proxy
Test-NetConnection 127.0.0.1 -Port 15432 -InformationLevel Quiet
```

Oczekuj `1/1` przy usłudze bazy i `True` przy porcie. Zaufanie dla certyfikatu HTTPS sprawdź przez `dotnet dev-certs https --check --trust`. Jeśli certyfikat wymaga zaufania, wykonaj `dotnet dev-certs https --trust`.

Kopia repozytorium na tym samym koncie Windows korzysta z istniejących ścieżek skonfigurowanych w .NET User Secrets. Jeśli konfigurujesz je na tym koncie po raz pierwszy, użyj publicznego pliku CA PostgreSQL i lokalnego katalogu kluczy:

```powershell
$project = '.\src\EasyExpenseTracker.Web\EasyExpenseTracker.Web.csproj'
$keyRing = Join-Path $env:LOCALAPPDATA 'EasyExpenseTracker\DataProtection-Keys'
$rootCertificate = Read-Host 'Pełna ścieżka do publicznego certyfikatu CA PostgreSQL'
New-Item -ItemType Directory -Path $keyRing -Force | Out-Null
dotnet user-secrets set 'DataProtection:KeyRingPath' $keyRing --project $project
dotnet user-secrets set 'PostgreSql:RootCertificate' $rootCertificate --project $project
Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'EasyExpenseTracker\PostgreSQL\app-password.dpapi') -PathType Leaf
```

Oczekuj `True` dla pliku DPAPI. Ten plik musi być przygotowany na koncie Windows uruchamiającym aplikację. Jeśli lokalna baza pochodzi z wcześniejszej wersji, zastosuj [migracje i uprawnienia z tej wersji](demo/Scenariusz.md#aktualizacja-przygotowanej-bazy).

Otwórz `EasyExpenseTracker.slnx` i uruchom profil **https** w Visual Studio przez `Ctrl+F5` albo użyj PowerShella:

```powershell
dotnet run --project .\src\EasyExpenseTracker.Web\EasyExpenseTracker.Web.csproj --launch-profile https
```

Otwórz [aplikację na localhost](https://localhost:7123). Do demonstracji użyj konta testowego zgodnie ze [scenariuszem](demo/Scenariusz.md).
