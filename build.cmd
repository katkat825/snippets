@echo off
setlocal
set ROOT=%~dp0
set LOG=%ROOT%build.log
cd /d "%ROOT%src"
taskkill /im Snippets.exe /f >nul 2>&1
echo === Snippets build %DATE% %TIME% === > "%LOG%"
dotnet --list-sdks >> "%LOG%" 2>&1
dotnet publish Snippets.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o "%ROOT%app" >> "%LOG%" 2>&1
echo PUBLISH_EXIT %ERRORLEVEL% >> "%LOG%"
if exist "%ROOT%app\Snippets.exe" (
  "%ROOT%app\Snippets.exe" --selftest "%ROOT%selftest.txt"
  echo SELFTEST_EXIT %ERRORLEVEL% >> "%LOG%"
)
echo DONE >> "%LOG%"
endlocal
