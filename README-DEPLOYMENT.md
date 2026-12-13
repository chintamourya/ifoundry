Act as a senior full-stack developer. Build a web application for managing
insurance rate tables used by a rating engine.

HIERARCHY
Product > Plan > Master Table (one per factor) > Sub-Table > Columns and Rows

1. PLANS
- Add, edit and delete plans under each product.

2. MASTER TABLES AND SUB-TABLES
- Each factor has a master table, and its tables sit under it as sub-tables.
- Add, edit and delete sub-tables.
- Version each table, with an effective-to date. Keep older versions saved.

3. COLUMNS AND ROWS
- Add, edit and remove columns and rows in any sub-table.
- Each column has a datatype: String, Number or Decimal.
- Input fields and validation must depend on the datatype.
- The last column is the result column. The system picks its value based on
  the preceding factor columns.
- Allow bulk add, subtract, multiply or divide on the result column.

4. LOOKUP TYPE (chosen when creating a sub-table)
- Single lookup: values only appear in the drop-down, with no corresponding
  values.
- Multi lookup: each value has corresponding values. When the user selects it
  on the drop-down page, those values are added to the request body.

5. FIELD TYPE
- When creating a sub-table, choose whether the field is User Input or
  Drop-down.
- Allow changing it later, especially from User Input to Drop-down, without
  losing existing data.

6. DROP-DOWN PAGE
- Show fields in parent-child order. A child field's options depend on the
  value selected in its parent.
- When a parent changes, reset its child fields.
- Display the generated request body based on the selections.

7. CALCULATIONS
- A separate section where each calculation has multiple formula lines using
  rate table values, each with its own result name.
- Result names can be selected from a drop-down and added or multiplied to
  get the final premium.

8. COMMON RULES (all pages)
- Show a confirmation warning before every delete. If the item has child
  records, say what else will be affected.
- Every page has a Submit button. Changes are saved only on Submit.
- Warn the user before leaving a page with unsaved changes.

Before coding, share the data model, screen list and a sample request body,
suggest a tech stack, and ask me about anything unclear.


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
