@echo off
setlocal
pushd "%~dp0"
dotnet build WALeg.sln -c Release || goto fail
dotnet test Tests -c Release --no-build || goto fail
dotnet run --project Checks -c Release --no-build || goto fail
popd
exit /b 0
:fail
popd
exit /b 1
