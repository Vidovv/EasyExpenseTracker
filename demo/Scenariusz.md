# Próba wersji demonstracyjnej

Użyj konta testowego. Plik [PlanListopad.csv](PlanListopad.csv) zawiera sześć fikcyjnych operacji obejmujących okres od 1 do 30 listopada 2026 r.

1. W **Moich wydatkach** wybierz **Importuj wyciąg** i otwórz plik. Pokaż sześć operacji w podglądzie, po czym kliknij **Zapisz operacje**.
2. Przejdź do **Operacji bankowych**. Przy pozycji **Premia** ustaw **Wpływ jednorazowy**. Przy obu przelewach ustaw **Przelew własny**. Zapisz każde oznaczenie.
3. W **Celach oszczędnościowych** dodaj **Kurs zawodowy**, kwotę docelową **1200 zł** i termin za co najmniej cztery miesiące. Wejdź w **Zaplanuj kolejne wpłaty**.
4. Wybierz wyciąg z sześcioma operacjami i miesiąc **listopad 2026**. Kliknij **Przelicz plan**, a następnie **Ustaw zakres wyciągu**. Podaj daty **01.11.2026–30.11.2026**, zaznacz potwierdzenie i zapisz zakres.
5. Wpisz rezerwę **200 zł**, wybierz kategorię **Jedzenie** i ustaw obniżkę **100 zł**. Kliknij **Przelicz plan**. Porównaj oba scenariusze na wykresie drogi do celu.
6. Wróć do szczegółów celu i zapisz wpłatę **300 zł**. Strona powinna pokazać **25% postępu** i **900 zł do zebrania**.

| Sprawdzenie przed zapisem wpłaty | Oczekiwany wynik |
|---|---:|
| Bilans wyciągu | 1300 zł |
| Bilans po pominięciu przelewów własnych | 800 zł |
| Przewidywana nadwyżka po pominięciu jednorazowej premii | 500 zł |
| Plan bazowy po zostawieniu rezerwy | 300 zł miesięcznie, 4 miesiące do celu |
| Plan po obniżce wydatków na jedzenie | 400 zł miesięcznie, 3 miesiące do celu |

Przy ponownej próbie możesz użyć nowego konta testowego. Import tego samego pliku na koncie, na którym jest już zapisany, wyświetli informację o duplikacie. Kwoty i wykres planu odpowiadają scenariuszom. Faktyczny postęp celu wynika z zapisanych wpłat.

## Aktualizacja przygotowanej bazy

Ten krok stosuje schemat i uprawnienia z tagu w przygotowanej bazie `easy_expense_tracker`. Wymaga działającego kontenera Swarm i istniejących ról `eet_owner`, `eet_app` oraz `eet_reader`. Uruchom go w katalogu czystej kopii.

Sprawdź `dotnet ef --version`. Jeśli brakuje narzędzia, zainstaluj wersję `10.0.10` poleceniem `dotnet tool install --global dotnet-ef --version 10.0.10`.

```powershell
& {
    $ErrorActionPreference = 'Stop'
    $project = '.\src\EasyExpenseTracker.Web'
    New-Item -ItemType Directory -Path .\artifacts -Force | Out-Null
    dotnet ef migrations script --project $project --startup-project $project --context ApplicationDbContext --idempotent --no-transactions --output .\artifacts\DemoSchema.sql
    if ($LASTEXITCODE -ne 0) { throw 'Nie udało się wygenerować migracji.' }

    $containers = @(docker --context desktop-linux ps --filter 'label=com.docker.swarm.service.name=easyexpensetracker_db' --format '{{.ID}}')
    if ($LASTEXITCODE -ne 0 -or $containers.Count -ne 1) {
        throw 'Oczekiwano jednego działającego kontenera PostgreSQL EasyExpenseTracker.'
    }

    $sql = @(
        'CREATE SCHEMA IF NOT EXISTS eet AUTHORIZATION eet_owner;'
        'CREATE SCHEMA IF NOT EXISTS eet_migrations AUTHORIZATION eet_owner;'
        'SET LOCAL ROLE eet_owner;'
        (Get-Content -Raw -LiteralPath '.\artifacts\DemoSchema.sql')
        'RESET ROLE;'
        (Get-Content -Raw -LiteralPath '.\deploy\apply-permissions.sql')
    )
    $sql | docker --context desktop-linux exec -i --user postgres ($containers[0]) psql -X -w -h /var/run/postgresql -U postgres -d easy_expense_tracker -v ON_ERROR_STOP=1 --single-transaction --file=-
    if ($LASTEXITCODE -ne 0) { throw 'Migracja lub uprawnienia nie zostały zatwierdzone.' }
}
```

Skrypt stosuje brakujące migracje i nadaje uprawnienia w jednej transakcji. Po zakończeniu ponownie uruchom aplikację profilem **https**.
