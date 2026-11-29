@echo off
setlocal enabledelayedexpansion

set CSC=C:\Users\Admin\.nuget\packages\microsoft.net.compilers\3.9.0\tools\csc.exe
if not exist "%CSC%" (
    echo [ERROR] Roslyn C# Compiler not found at: %CSC%
    exit /b 1
)

echo ========================================================
echo       BUILDING LUSHCARE APP AND TEST SUITES (GATE 0)    
echo ========================================================

echo [1/5] Compiling Main Application (MaxCare.exe)...
"%CSC%" @build.rsp
if %ERRORLEVEL% neq 0 (
    echo [FAILED] Failed to build MaxCare.exe
    exit /b %ERRORLEVEL%
)
echo [OK] MaxCare.exe built successfully.

echo.
echo [2/5] Compiling TestModuleVerification.exe...
"%CSC%" @build_test.rsp
if %ERRORLEVEL% neq 0 (
    echo [FAILED] Failed to build TestModuleVerification.exe
    exit /b %ERRORLEVEL%
)
echo [OK] TestModuleVerification.exe built successfully.

echo.
echo [3/5] Compiling TestDangBai.exe...
"%CSC%" @build_dangbai_test.rsp
if %ERRORLEVEL% neq 0 (
    echo [FAILED] Failed to build TestDangBai.exe
    exit /b %ERRORLEVEL%
)
echo [OK] TestDangBai.exe built successfully.

echo.
echo [4/5] Compiling TestFixturesVerification.exe...
"%CSC%" /target:exe /out:Tests\TestFixturesVerification.exe Tests\TestFixtures.cs Tests\TestFixturesVerification.cs
if %ERRORLEVEL% neq 0 (
    echo [FAILED] Failed to build TestFixturesVerification.exe
    exit /b %ERRORLEVEL%
)
echo [OK] TestFixturesVerification.exe built successfully.

echo.
echo [5/5] Compiling TestStage3Lifecycle.exe...
"%CSC%" @build_stage3_test.rsp
if %ERRORLEVEL% neq 0 (
    echo [FAILED] Failed to build TestStage3Lifecycle.exe
    exit /b %ERRORLEVEL%
)
echo [OK] TestStage3Lifecycle.exe built successfully.

echo.
echo ========================================================
echo        ALL TARGETS COMPILED SUCCESSFULLY (GATE 0 PASSED)
echo ========================================================
exit /b 0
