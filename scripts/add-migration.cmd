@echo off
rem Creates an EF Core migration for the middleware database.
rem Usage (from any folder):  scripts\add-migration.cmd AddSystemLogs
if "%~1"=="" (
  echo Usage: scripts\add-migration.cmd MigrationName
  exit /b 1
)
pushd "%~dp0.."
dotnet tool restore || goto :fail
dotnet ef migrations add %1 --project src\Middleware\NextIT.Middleware.Infrastructure --startup-project src\Middleware\NextIT.Middleware.Web --output-dir Persistence\Migrations || goto :fail
popd
echo.
echo Migration %1 created in src\Middleware\NextIT.Middleware.Infrastructure\Persistence\Migrations
exit /b 0
:fail
popd
exit /b 1
