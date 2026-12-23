@echo off
setlocal EnableExtensions EnableDelayedExpansion
set "PATH=%SystemRoot%\System32;%PATH%"

set "PROJECT_DIR=%~dp0.."
for %%I in ("%PROJECT_DIR%") do set "PROJECT_DIR=%%~fI"
set "PROJECT=%PROJECT_DIR%\EEE.csproj"
set "FRAMEWORK=net10.0-windows10.0.19041.0"
set "OUTPUT_DIR=%PROJECT_DIR%\Platforms\dist"
set "ARTIFACTS_DIR=%TEMP%\HealthClique-build\windows"
set "DOTNET=%ProgramFiles%\dotnet\dotnet.exe"
if not exist "%DOTNET%" set "DOTNET=dotnet"
if /i "%DOTNET%"=="dotnet" if not exist "%SystemRoot%\System32\where.exe" (
	echo ERROR: .NET SDK not found. Install the .NET 10 SDK and restart the terminal.
	goto :failed
)

if not exist "%PROJECT%" (
	echo ERROR: Could not find "%PROJECT%".
	goto :failed
)

call "%~dp0checkinstallrequiredpackages.bat" --check-only
if errorlevel 1 goto :failed

if exist "%ARTIFACTS_DIR%" (
	rmdir /s /q "%ARTIFACTS_DIR%"
)

pushd "%PROJECT_DIR%"
if errorlevel 1 (
	echo ERROR: Could not enter project directory "%PROJECT_DIR%".
	goto :failed
)
"%DOTNET%" publish "%PROJECT%" -f "%FRAMEWORK%" -c Release --artifacts-path "%ARTIFACTS_DIR%" -p:PublishReadyToRun=false -p:WindowsInstallerBuild=true -v:q %*
set "RESULT=%ERRORLEVEL%"
if %RESULT% equ 0 (
	if exist "%ARTIFACTS_DIR%\publish\EEE\release_net10.0-windows10.0.19041.0_win-x64" (
		if exist "%OUTPUT_DIR%\windows" rmdir /s /q "%OUTPUT_DIR%\windows"
		mkdir "%OUTPUT_DIR%\windows"
		"%SystemRoot%\System32\robocopy.exe" "%ARTIFACTS_DIR%\publish\EEE\release_net10.0-windows10.0.19041.0_win-x64" "%OUTPUT_DIR%\windows" /E /PURGE >nul
		set "COPY_RESULT=%ERRORLEVEL%"
		if !COPY_RESULT! GEQ 8 (
			echo ERROR: Could not copy the Windows publish output.
			set "RESULT=1"
		) else (
		if exist "%OUTPUT_DIR%\bin" rmdir /s /q "%OUTPUT_DIR%\bin"
		if exist "%OUTPUT_DIR%\obj" rmdir /s /q "%OUTPUT_DIR%\obj"
		if exist "%OUTPUT_DIR%\publish" rmdir /s /q "%OUTPUT_DIR%\publish"
		)
	) else (
		echo ERROR: Windows publish output was not found under "%ARTIFACTS_DIR%\publish\EEE".
		set "RESULT=1"
	)
	if "!RESULT!"=="0" (
		echo Windows build published successfully to:
		echo %OUTPUT_DIR%\windows
	)
)
popd
goto :finished

:failed
set "RESULT=1"

:finished
if not "%BUILDWINDOWS_NO_PAUSE%"=="1" (
	echo.
	echo Build script finished with exit code %RESULT%.
	echo Press any key to close this window.
	pause >nul
)
exit /b %RESULT%
