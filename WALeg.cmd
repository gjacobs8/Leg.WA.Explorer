@echo off
dotnet "%~dp0run\cli\WALeg.dll" %*
exit /b %errorlevel%
