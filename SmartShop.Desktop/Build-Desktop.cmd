@echo off
setlocal
cd /d "%~dp0"
set "ROOT=%~dp0.."
if not exist "%ROOT%\SmartShop.Web\SmartShop.Web.csproj" set "ROOT=%USERPROFILE%\SmartShop-Final-Test"
if not exist "%ROOT%\SmartShop.Web\SmartShop.Web.csproj" goto missing
if not exist "%ROOT%\SmartShop\UI\login.html" goto missing
if not exist "%ROOT%\SmartShop\Data\shelf_items.txt" goto missing
echo Using project in "%ROOT%"
echo [1/4] Running SmartShop tests...
dotnet test "%ROOT%\SmartShop.slnx" -c Release || goto fail
set "DEST=%LOCALAPPDATA%\SmartShopGroup6\Build-%RANDOM%-%RANDOM%"
echo [2/4] Publishing the local server...
dotnet publish "%ROOT%\SmartShop.Web\SmartShop.Web.csproj" -c Release -r win-x64 --self-contained true -o "%DEST%\SmartShop.Web" || goto fail
echo [3/4] Building the Windows app...
dotnet publish "%~dp0SmartShop.Desktop.csproj" -c Release -r win-x64 --self-contained true -o "%DEST%" || goto fail
for %%D in (UI Data Storage) do (
  xcopy "%ROOT%\SmartShop\%%D\*" "%DEST%\SmartShop\%%D\" /E /I /Y /Q || goto fail
)
if not exist "%DEST%\SmartShop.Web\SmartShop.Web.exe" goto fail
if not exist "%DEST%\SmartShop.Desktop.exe" goto fail
if not exist "%DEST%\SmartShop\UI\login.html" goto fail
echo [4/4] Creating a desktop shortcut...
echo App folder is "%DEST%"
powershell.exe -NoProfile -Command "$ErrorActionPreference='Stop'; $link=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'SmartShop Group 6.lnk'; $s=(New-Object -ComObject WScript.Shell).CreateShortcut($link); $s.TargetPath=Join-Path $env:DEST 'SmartShop.Desktop.exe'; $s.WorkingDirectory=$env:DEST; $s.Save()" || goto fail
echo Done. Use SmartShop Group 6 on your desktop next time.
start "" "%DEST%\SmartShop.Desktop.exe"
pause
exit /b 0
:missing
echo Project missing. Put SmartShop.Desktop beside SmartShop.Web in SmartShop-Final-Test.
:fail
echo Build incomplete. Please keep this window open and check the first error above.
pause
exit /b 1
