/* =====================================================================
   Template: let the IIS application pool identity use the database.
   1. Replace RateAnalyserPool with your application pool name.
   2. Run on the SQL Server (the login part in master, the user part in the RateAnalyser database).
   The API only needs read/write on data. It does not create or alter tables.
   ===================================================================== */

-- In master (once per server). Skip if the server is joined to the domain and you use a domain account instead.
-- CREATE LOGIN [IIS APPPOOL\RateAnalyserPool] FROM WINDOWS;

USE RateAnalyser;
GO
-- CREATE USER [IIS APPPOOL\RateAnalyserPool] FOR LOGIN [IIS APPPOOL\RateAnalyserPool];
-- ALTER ROLE db_datareader ADD MEMBER [IIS APPPOOL\RateAnalyserPool];
-- ALTER ROLE db_datawriter ADD MEMBER [IIS APPPOOL\RateAnalyserPool];
GO
