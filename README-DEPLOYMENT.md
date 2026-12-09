# Complete RateAnalyser application

This is the entire project, not a patch. Original API and SQL files are retained, with the six-screen browser UI, globalization fix, Docker/GHCR workflow and diagnostic endpoints integrated. The browser UI is served at `/`; former JSON metadata is at `/api-info`. No additional frontend hosting is needed.

## Existing GitHub and Azure deployment (Windows CMD)

Extract the ZIP to a separate directory, e.g. `C:\Users\A S\Downloads\RateAnalyser_Full`. Use your existing Git checkout to preserve its history. First verify it is clean (`git status`) and back up any local work. Copy the full project into that checkout (no .git is included):

```cmd
robocopy "C:\Users\A S\Downloads\RateAnalyser_Full\RateAnalyser.Api" "C:\Users\A S\Downloads\RateAnalyser.Api" /E /XD .git bin obj .vs
cd /d "C:\Users\A S\Downloads\RateAnalyser.Api"
git status
git diff
git add Dockerfile .dockerignore .gitignore .github/workflows/build.yml src/RateAnalyser.Api/Program.cs src/RateAnalyser.Api/RateAnalyser.Api.csproj src/RateAnalyser.Api/Data/SqlConnectionFactory.cs src/RateAnalyser.Api/wwwroot RateAnalyser.http README-DEPLOYMENT.md
git commit -m "Integrate complete RateAnalyser web application"
git push origin main
git rev-parse HEAD
```

Robocopy exit codes 0–7 are normally nonfatal. Review any other changed files before staging. Never stage secrets. Confirm the GitHub Actions build succeeded. In Azure Cloud Shell (Bash):

```bash
az containerapp update --name ifoundry --resource-group iuriva-rg --image ghcr.io/chintamourya/ifoundry:YOUR_COMMIT_SHA -o table
```

Keep the current `sql-connection` secret and its environment variable reference; database is `ifoundry-test`, port is 8000. No SQL reseeding or new Azure resources are needed. Do not overwrite credentials with local defaults. If database authentication still fails, troubleshoot `/health` logs before testing sign-in. Keep ingress restricted while Dummy auth is active.

## Acceptance checks
- `/live` returns Running; `/health` returns Healthy; `/` shows login.
- Login with test-only credentials, open Motor TPL and Comprehensive; verify both master tables, add/edit/delete a disposable row, import CSV/XLSX on disposable test data, validate and verify invalidation after edits.
- Select Sedan, Toyota, Camry, Riyadh, 11564, Central; check cascading options and XML preview; analyse, verify mock marker and download/open both PDF and Excel. Test new analysis and sign-out.
- Home plans are listed but not configured for rating; no fabricated definitions.

## Limitations
JavaScript syntax checked; .NET compilation, browser interaction and Azure SQL integration not executed in this environment. Real LDAP/OIDC, real GetRate XML contracts/credentials and Home rating definitions were not supplied. Mock premiums are not actual rates. Keep credentials outside Git, rotate exposed secrets, and use least-privilege database access before broader use. Existing backend package versions are unchanged; pin versions after verified restore. UI is based on the provided six screens, not pixel-perfect tested.
