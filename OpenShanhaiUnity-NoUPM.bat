@echo off
set "UNITY_EXE=D:\Program Files\Unity\Editor\6000.3.26f1\Editor\Unity.exe"
set "PROJECT_DIR=%~dp0UnityProject"
start "ShanhaiUnity" "%UNITY_EXE%" -projectPath "%PROJECT_DIR%" -noUpm
