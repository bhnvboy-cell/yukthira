@echo off
REM Auto build + test on file changes. Pass -Once for a single run.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\dev-watch.ps1" %*
