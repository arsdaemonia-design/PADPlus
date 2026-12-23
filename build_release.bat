@echo off
title PAD+ - Empaquetador de Release
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build_release.ps1" -Version "1.0.0"
pause
