# Компоненты AVEN ZAPRET 1.8.0

AVEN ZAPRET — самостоятельная графическая оболочка для Windows. Авторы перечисленных ниже проектов не выпускают и не сопровождают AVEN. В исходниках интерфейса нет установленных драйверов, пользовательских настроек или двоичных файлов из сборки Flowseal.

При сборке `src/build.ps1` встраивает в EXE оригинальный архив [Flowseal 2.0.0](https://github.com/Flowseal/zapret-discord-youtube/releases/tag/2.0.0). Его SHA-256

```text
D684DD566FF286A4C4FC5615E06455058859F01E98142E2853468A9509AC3D70
```

| Компонент | Исходный проект | Условия |
| --- | --- | --- |
| Стратегии, списки и Lua-файлы | [Flowseal 2.0.0](https://github.com/Flowseal/zapret-discord-youtube/tree/2.0.0) | [MIT и уведомления о компонентах](licenses/Flowseal.txt) |
| `winws2.exe` | [zapret2 v1.0.7](https://github.com/bol-van/zapret2/tree/v1.0.7) | [MIT](licenses/zapret2.txt) |
| `WinDivert.dll` и `WinDivert64.sys` | [WinDivert 2.2.2](https://github.com/basil00/WinDivert/tree/v2.2.2) | [LGPL v3 или GPL v2](licenses/WinDivert.txt) |
| `cygwin1.dll` | [Cygwin 3.4.10](https://github.com/cygwin/cygwin/tree/cygwin-3.4.10) | [Условия Cygwin](licenses/Cygwin.txt), [LGPL v3+](licenses/LGPL-3.0.txt), [GPL v3](licenses/GPL-3.0.txt) |

**Copyright (c) 2016–2026 bol-van**  
**Copyright (c) 2024–2026 Flowseal**

Тексты уведомлений и лицензий находятся в каталоге `licenses`. Ссылки на исходники сторонних проектов приведены в таблице. Версии компонентов относятся к встроенной сборке. После обновления через AVEN состав может измениться.

Двоичные файлы берутся непосредственно из архива Flowseal. Версия zapret2 указана по строке версии в EXE, версия Cygwin — по сведениям о DLL. SHA-256 драйвера WinDivert совпадает с файлом x64 выпуска 2.2.2-A. DLL из Flowseal отличается от DLL из 2.2.2-A двумя байтами заголовка PE. Побайтовое совпадение бинарных файлов со сборками из опубликованных исходников не проверялось.

Расширенная проверка может загружать список адресов [DPI Checkers](https://github.com/hyperion-cs/dpi-checkers). Необязательная библиотека [KeraLua](https://github.com/NLua/KeraLua) используется только в тестах.

Указанные лицензии относятся к соответствующим сторонним компонентам. Отдельная лицензия на исходники интерфейса AVEN в этой версии не выбрана.

## VPN

Для VPN программа автоматически загружает отдельное ядро [sing-box 1.14.12](https://github.com/SagerNet/sing-box/tree/v1.14.12). Контрольные суммы закреплены в src/VpnRuntime.cs. Для отображения флагов в EXE встроен набор изображений [flag-icons 7.10.0](https://github.com/lipis/flag-icons) в виде PNG 80×60, © Panayiotis Lipiridis, MIT. Текст лицензии находится в licenses/flag-icons.txt и внутри src/flags.dat.

Для VLESS с транспортом XHTTP при первом использовании отдельно загружается [Xray-core 26.12.22](https://github.com/XTLS/Xray-core/tree/v26.12.22). Хеши архива и EXE закреплены в src/XrayCore.cs. Лицензия из архива сохраняется рядом с xray.exe. [Исходники этой версии](https://github.com/XTLS/Xray-core/archive/refs/tags/v26.12.22.zip).
