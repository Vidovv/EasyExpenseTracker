GRANT CONNECT ON DATABASE easy_expense_tracker TO eet_app, eet_reader;

GRANT USAGE ON SCHEMA eet TO eet_app, eet_reader;

GRANT SELECT, INSERT, UPDATE ON TABLE eet."AspNetUsers" TO eet_app;

GRANT SELECT ON TABLE eet."AspNetRoles", eet."AspNetUserRoles",
    eet."AspNetUserClaims", eet."AspNetRoleClaims" TO eet_app;

GRANT SELECT ("ImportRowNumber", "PlanningKind"), UPDATE ("PlanningKind")
    ON TABLE eet."BankTransactions" TO eet_app;
GRANT SELECT, INSERT ON TABLE eet."BankStatementPeriods" TO eet_app;
GRANT UPDATE ("CoveredFrom", "CoveredTo") ON TABLE eet."BankStatementPeriods" TO eet_app;

GRANT SELECT, INSERT, DELETE ON TABLE eet."Expenses" TO eet_app;

GRANT UPDATE ("OccurredOn", "Description", "Amount", "Category")
    ON TABLE eet."Expenses" TO eet_app;

GRANT SELECT, INSERT ON TABLE eet."SavingsGoals", eet."SavingsContributions"
    TO eet_app;

GRANT SELECT ON TABLE eet."AspNetRoles", eet."Expenses" TO eet_reader;

GRANT SELECT ("Id", "UserName", "EmailConfirmed")
    ON TABLE eet."AspNetUsers" TO eet_reader;

GRANT INSERT, DELETE ON TABLE eet."BankTransactions" TO eet_app;

GRANT SELECT ("UserId", "ImportFileHash", "Id", "OccuredOn",
              "Description", "BankCategory", "Amount", "Currency")
    ON TABLE eet."BankTransactions" TO eet_app;

GRANT SELECT ("OccuredOn", "Amount", "Currency")
    ON TABLE eet."BankTransactions" TO eet_reader;

