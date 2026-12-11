#!/bin/bash
# Double-click to install حوّلني: builds it, puts it in Applications, adds a Desktop shortcut, opens it.
cd "$(dirname "$0")"
clear
echo "== تثبيت حوّلني =="
echo
if ! xcode-select -p >/dev/null 2>&1; then
  echo "البرنامج يحتاج أدوات أبل المجانية (مرة وحدة بس)."
  echo "بتطلع نافذة: اضغط «تثبيت» ووافق، وانتظر لين تخلص... هالنافذة تكمل لحالها."
  xcode-select --install >/dev/null 2>&1
  until xcode-select -p >/dev/null 2>&1; do sleep 5; done
  echo "تم تثبيت الأدوات."
fi
echo "جاري البناء والتثبيت..."
if bash build.sh; then
  echo
  echo "خلاص! «حوّلني» في مجلد التطبيقات وعلى سطح المكتب."
  echo "فعّل له الصلاحيتين اللي يطلبهم الماك، بعدين اقفله وافتحه من جديد (الخطوات في README.txt)."
else
  echo
  echo "صار خطأ. صوّر هالنافذة وأرسلها."
fi
echo
read -n 1 -s -r -p "اضغط أي زر عشان تقفل..."