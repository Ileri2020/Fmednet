@echo off
setlocal EnableExtensions

set "PROJECT_DIR=%~dp0.."
for %%I in ("%PROJECT_DIR%") do set "PROJECT_DIR=%%~fI"
set "PROJECT=%PROJECT_DIR%\EEE.csproj"
set "DOTNET=%ProgramFiles%\dotnet\dotnet.exe"
if not exist "%DOTNET%" set "DOTNET=dotnet"

if not exist "%PROJECT%" (
	echo ERROR: Could not find "%PROJECT%".
	goto :failed
)

"%DOTNET%" --version >nul 2>nul
if errorlevel 1 (
	echo ERROR: .NET SDK not found. Install the .NET 10 SDK and restart the terminal.
	goto :failed
)

if not defined FASTRELOAD_FRAMEWORK set "FASTRELOAD_FRAMEWORK=windows"
if /i "%FASTRELOAD_FRAMEWORK%"=="windows" (
	set "FRAMEWORK=net10.0-windows10.0.19041.0"
	set "FASTRELOAD_PLATFORM=windows"
) else if /i "%FASTRELOAD_FRAMEWORK%"=="android" (
	set "FRAMEWORK=net10.0-android"
	set "FASTRELOAD_PLATFORM=android"
) else (
	echo ERROR: FASTRELOAD_FRAMEWORK must be windows or android.
	goto :failed
)

if /i "%FASTRELOAD_PLATFORM%"=="android" call :check_android
if errorlevel 1 goto :failed

call "%~dp0checkinstallrequiredpackages.bat" --check-only
if errorlevel 1 goto :failed

"%SystemRoot%\System32\tasklist.exe" /FI "IMAGENAME eq HealthClique.exe" /NH | "%SystemRoot%\System32\findstr.exe" /i /c:"HealthClique.exe" >nul
if not errorlevel 1 (
	echo ERROR: HealthClique.exe is already running and may lock the Windows build output.
	echo Close the existing app window, then start fast reload again.
	goto :failed
)

pushd "%PROJECT_DIR%"
if errorlevel 1 (
	echo ERROR: Could not enter project directory "%PROJECT_DIR%".
	goto :failed
)
if /i "%~1"=="--help" (
	echo Usage: set FASTRELOAD_FRAMEWORK=windows^|android - default windows - then run %~nx0 [dotnet-watch-options]
	"%DOTNET%" watch --help
	set "RESULT=%ERRORLEVEL%"
	popd
	goto :finished
)
set "OUTPUT_DIR=%LOCALAPPDATA%\HealthClique\watch-artifacts"
set "DOTNET_USE_POLLING_FILE_WATCHER=1"
echo Starting .NET watch for %FRAMEWORK% with automatic restart on code changes. Press Ctrl+C to stop.
"%DOTNET%" watch --no-hot-reload --project "%PROJECT%" --framework "%FRAMEWORK%" --artifacts-path "%OUTPUT_DIR%" run %*
set "RESULT=%ERRORLEVEL%"
popd
if not "%RESULT%"=="0" echo .NET hot reload exited with code %RESULT%.
goto :finished

:check_android
if not defined ANDROID_SDK_ROOT if defined ANDROID_HOME set "ANDROID_SDK_ROOT=%ANDROID_HOME%"
if not defined ANDROID_SDK_ROOT set "ANDROID_SDK_ROOT=%LOCALAPPDATA%\Android\Sdk"
if not defined ANDROID_HOME set "ANDROID_HOME=%ANDROID_SDK_ROOT%"
if not exist "%ANDROID_SDK_ROOT%\platforms\android-36\android.jar" (
	echo ERROR: Android SDK Platform 36 was not found at "%ANDROID_SDK_ROOT%".
	exit /b 1
)
if not defined JAVA_HOME (
	echo ERROR: JAVA_HOME is not set. Install JDK 21 and set JAVA_HOME to its installation folder.
	exit /b 1
)
if not exist "%JAVA_HOME%\bin\java.exe" (
	echo ERROR: JAVA_HOME does not point to a JDK: "%JAVA_HOME%".
	exit /b 1
)
exit /b 0

:failed
set "RESULT=1"

:finished
if not "%FASTRELOAD_NO_PAUSE%"=="1" (
	echo.
	echo Press any key to close this window.
	pause >nul
)
exit /b %RESULT%
