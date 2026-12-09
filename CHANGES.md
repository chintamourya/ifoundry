# Code review fixes

Reviewed all 31 source files, the three SQL scripts, web.config and the developer guide.
The original solution compiles (checked on the .NET 10 SDK with stand-ins for Dapper / SqlClient / OpenApi, because nuget.org
was not reachable). The fixes below were each reproduced with a failing test first, then re-tested.
The SQL scripts and the real Dapper / SqlClient calls could not be run here: see "Still to verify".

## Fixed

| # | Where | Problem | Fix |
|---|-------|---------|-----|
| 1 | Export/XlsxReader.cs | Uploaded .xlsx files were parsed with DTDs ON (`XDocument.Load(stream)` default). The guide says "DTDs disabled". Entities were expanded. | XmlReader with `DtdProcessing.Prohibit`, no resolver. |
| 2 | Export/XlsxReader.cs, CsvReader.cs | No limit on decompressed size, columns or rows: a 60 KB zip expanded to 60 MB XML and was accepted; a file full of blank rows built millions of lists before the 5000-row check. | 50 M character cap, 500 column cap, readers stop at `MaxImportRows + 1` rows (HTTP 413). |
| 3 | Export/XlsxReader.cs | Cells without an `r="B7"` attribute (allowed by the format) all landed in column A, overwriting each other. | Column counter used when `r` is missing. |
| 4 | Export/XlsxReader.cs | Phonetic text (`rPh`) was appended to shared-string values ("RiyadhPHONETIC"). | Only `t` and `r/t` are read. |
| 5 | Services/RatingClient.cs | Missing `Rating:BaseUrl` threw `ApiException(500)`: not a `RatingException`, so the run was **not saved as Failed** and no 502 was returned, contrary to guide 4.5. | Now a `RatingException` (saved, 502 with analysis id). Invalid URL is handled the same way. |
| 6 | Services/RatingClient.cs | Empty `Rating:Path` produced `BaseUrl + "/"`, so a BaseUrl that is already the full endpoint got a trailing slash. | No slash added when Path is empty. |
| 7 | Services/RatingClient.cs | A browser disconnect (`TaskCanceledException`) was reported as "did not answer within 30 seconds". | Caller cancellation is re-thrown; only a real timeout gives the timeout message. |
| 8 | Services/ResponseParser.cs | Premium text was parsed with `NumberStyles.Any`: `(100)` -> -100, `100-` -> -100, `1e3` -> 1000. | Only sign, thousands separators and decimal point. |
| 9 | Data/Repository.cs | Master rows were read as `Dictionary<string,string>`. A row inserted by SQL script with `"PostalCode": 11564` (number), `null` or `true` made **the whole master-data screen, every dropdown and Analyse fail with 500**. The guide tells admins to load rows by SQL. | `ParseRowJson` reads any scalar as text. |
| 10 | Data/Repository.cs | Validate upsert (`UPDATE` then `INSERT` if no row) was not atomic: two people pressing Validate at once could hit a primary-key error. | `UPDLOCK, SERIALIZABLE` inside a transaction. |
| 11 | Models/Dtos.cs | `{"values": null}` or `{"factors": null}` caused a `NullReferenceException` (500). | Dictionaries never become null. |
| 12 | Services/AuthService.cs | A username longer than 100 characters failed the INSERT into `UserSession` (500). | 400 with a clear message; display name capped at 200. |
| 13 | Services/MasterDataService.cs | Import with `mode=replace` and a file of only blank data rows **deleted the whole table** and imported nothing. | 400, nothing is changed. |
| 14 | Endpoints/Endpoints.cs | `?makename=a&MakeName=b` on the options call threw (`ToDictionary` duplicate key) -> 500. | Dictionary filled by hand. |
| 15 | Services/AnalysisService.cs | Values were matched case-insensitively but sent to the rating service as typed (`toyota`), not as stored (`Toyota`). A case-sensitive rating table would return nothing. | Values are replaced by the master data's own spelling. |
| 16 | Services/AnalysisService.cs | `DECIMAL(18,4)` made a reloaded result show `1184.8300` while Analyse returned `1184.83`. History dates were also not marked UTC. | Padding zeros removed; history `createdUtc` is UTC. |

Checked and found correct (no change): SQL scripts' structure, parameterised SQL, token hashing and session lookup, PDF object
numbering and xref offsets (a 7-page PDF opens in poppler), Excel writer (opens in openpyxl and in our own reader),
CORS headers on error responses (tested on the running app: present on 400 / 401 / 500), IIS settings in web.config.

## Not changed (decisions for you)

* Sign-in accepts any credentials (documented prototype). Anyone can validate master data and run analyses: there are no roles.
  Add login throttling when a real provider is plugged in.
* "Validated" race: if someone edits a row in the second while another person's Validate is running, the stored result can be
  "valid" for data that changed. A row-version column would close it.
* `GET .../factors/{f}/options` and Analyse load every row of every master table of the plan each time. Fine for thousands of
  rows; cache or query per table if tables grow.
* A failed or cancelled analysis where the client disconnects before the rating call ends is not stored.
* CSV is read as UTF-8; a Windows-1252 CSV (Excel "CSV" on some machines) shows accented characters wrongly.
* Excel dates and numbers with leading zeros (postal codes) arrive as serial numbers / without the zero: use text cells.
* Floating package versions (`Dapper 2.*`, `SqlClient 6.*`) should be pinned after the first restore.

## Still to verify on your side
Run `database/001_schema.sql` and `002_seed.sql` on a real SQL Server and walk through `RateAnalyser.http`; the Dapper / SqlClient
calls were compiled against stand-ins only.
