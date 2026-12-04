@echo off
dotnet "%~dp0run\WALeg.dll" %*
exit /b %errorlevel%
