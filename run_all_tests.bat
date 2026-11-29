@echo off
setlocal

echo ========================================================
echo           RUNNING ALL GATE 0 TEST SUITES               
echo ========================================================

echo [SUITE 1/4] Running Gate 0.4 Fixtures Isolation Check...
Tests\TestFixturesVerification.exe
if %ERRORLEVEL% neq 0 (
    echo [FAIL] TestFixturesVerification failed with exit code %ERRORLEVEL%
    exit /b %ERRORLEVEL%
)

echo.
echo [SUITE 2/4] Running Gate 0.3 DangBai Posting Suite (20 TCs)...
Tests\TestDangBai.exe
if %ERRORLEVEL% neq 0 (
    echo [FAIL] TestDangBai failed with exit code %ERRORLEVEL%
    exit /b %ERRORLEVEL%
)

echo.
echo [SUITE 3/4] Running Module Verification Suite (--all)...
Tests\TestModuleVerification.exe --all
if %ERRORLEVEL% neq 0 (
    echo [FAIL] TestModuleVerification failed with exit code %ERRORLEVEL%
    exit /b %ERRORLEVEL%
)

echo.
echo [SUITE 4/4] Running Stage 3 Lifecycle Suite...
Tests\TestStage3Lifecycle.exe
if %ERRORLEVEL% neq 0 (
    echo [FAIL] TestStage3Lifecycle failed with exit code %ERRORLEVEL%
    exit /b %ERRORLEVEL%
)

echo.
echo ========================================================
echo      ALL TEST SUITES PASSED! GATE 0 VERIFIED COMPLIANT   
echo ========================================================
exit /b 0
