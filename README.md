# RateAnalyser API

.NET 10 Web API behind the RateAnalyser UI. Stores products, plans, master data and analysis runs in SQL Server,
sends XML rating requests to Apigee / iFoundry (or a built-in mock) and produces Excel and PDF exports.

Full developer guide: `RateAnalyser_API_Developer_Guide.docx`.

## Layout
```
database/001_schema.sql                tables (safe to re-run)
database/002_seed.sql                  Motor + Home sample configuration from the UI screens
database/003_permissions_template.sql  grants for the IIS app pool identity
src/RateAnalyser.Api/                  the API (Program.cs, Endpoints, Services, Data, Auth, Export)
RateAnalyser.http                      sample request for every endpoint
```

## Run locally
1. SQL Server 2016+ (Express is fine). Create a database `RateAnalyser`, then run `001_schema.sql` and `002_seed.sql`.
2. Edit `ConnectionStrings:RateAnalyser` in `src/RateAnalyser.Api/appsettings.json` (or use user-secrets / env vars).
3. `cd src/RateAnalyser.Api && dotnet run`
4. Open `RateAnalyser.http`, send **Sign in**, paste the token into `@token`, then walk through the calls top to bottom.
   OpenAPI JSON is at `/openapi/v1.json` in Development.

Prerequisite: .NET 10 SDK. The first restore needs access to nuget.org (Dapper, Microsoft.Data.SqlClient, Microsoft.AspNetCore.OpenApi).

## Publish to IIS
```
dotnet publish src/RateAnalyser.Api -c Release -o publish
```
Copy `publish` to the server, create a site, set the application pool to **.NET CLR version: No Managed Code**.
The server needs the **ASP.NET Core Hosting Bundle for .NET 10**. Details are in the developer guide.

## Configuration that matters
| Key | Meaning |
|---|---|
| `ConnectionStrings:RateAnalyser` | SQL Server connection |
| `Auth:Provider` | `Dummy` = any credentials accepted (prototype only) |
| `Rating:Mode` | `Mock` = fake premium, `Http` = POST XML to `Rating:BaseUrl` + `Rating:Path` |
| `Rating:Headers` | e.g. an Apigee API key header |
| `App:RequireValidatedMasterData` | block Analyse until master data is validated |
| `App:AllowedOrigins` | CORS origins when the UI is hosted elsewhere |

Override any key with an environment variable using `__`, for example `Rating__Mode=Http`.

## Before go-live
- Replace the dummy sign-in (implement `IAuthProvider`).
- Set `Rating:Mode=Http`, point it at the real endpoint, and set the real XPaths in `dbo.ProductPlan.PremiumXPath` and `dbo.PlanResultField`.
- Adjust `XmlRequestBuilder` if the real GetRate request differs from the prototype XML.
