#!/bin/bash
# Builds Scan2Sides.exe against the .NET Framework 4.8 reference assemblies (runs on stock Windows 10/11).
set -e
cd "$(dirname "$0")"
API=/usr/lib/mono/4.8-api
REFS="-nostdlib -r:$API/mscorlib.dll -r:$API/System.dll -r:$API/System.Core.dll -r:$API/System.Drawing.dll -r:$API/System.Windows.Forms.dll -r:$API/Microsoft.CSharp.dll"
mkdir -p bin
CORE=$(find src/Core src/Scanning -name '*.cs')
if [ "$1" != "app" ]; then
  mcs -target:exe -out:bin/Tests.exe -optimize+ -langversion:5 $REFS $CORE tests/Tests.cs
fi
if [ "$1" != "tests" ]; then
  ICON="-win32icon:assets/app.ico -resource:assets/app.ico,Scan2Sides.app.ico -resource:assets/logo.png,Scan2Sides.logo.png"
  mcs -target:winexe -out:bin/Scan2Sides.exe -optimize+ -langversion:5 $ICON $REFS $(find src -name '*.cs')
fi
