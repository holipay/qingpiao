@echo off
echo ========================================
echo 清票（QingPiao）发布脚本
echo ========================================
echo.

echo 正在清理...
dotnet clean -c Release -q

echo 正在发布...
dotnet publish -c Release -r win-x64 --self-contained

if %ERRORLEVEL% NEQ 0 (
    echo 发布失败！
    pause
    exit /b 1
)

echo.
echo ========================================
echo 发布成功！
echo ========================================
echo.
echo 产物位置: src\QingPiao\bin\Release\net10.0\win-x64\publish\
echo.
echo 文件列表:
dir /b src\QingPiao\bin\Release\net10.0\win-x64\publish\
echo.

pause
