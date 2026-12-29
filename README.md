<p align="center">
  <img src="docs/images/cover.png" width="100%" alt="AVEN ZAPRET — автоподбор обхода для Discord и YouTube на Windows x64">
</p>

<p align="center">
  <a href="https://github.com/Ezfff123znerni/AVEN-ZAPRET/releases/latest/download/AVEN-ZAPRET.exe"><img src="docs/images/download.png" alt="Скачать для Windows" width="227"></a>&nbsp;
  <a href="docs/GUIDE.md"><img src="docs/images/guide.png" alt="Инструкция" width="155"></a>&nbsp;
  <a href="https://discord.gg/grNbCaGdxJ"><img src="docs/images/discord.png" alt="Сервер Discord" width="122"></a>
</p>

**AVEN ZAPRET** — независимый интерфейс для сборки [Flowseal](https://github.com/Flowseal/zapret-discord-youtube). Выбери «Автоматический» и нажми «Включить». AVEN сравнит варианты и повторит подбор, если YouTube или Discord перестанет отвечать.

<img src="docs/images/home.png" alt="Главное окно с активным автоматическим режимом, графиками доступности и настройками запуска" width="100%">

## Первый запуск

1. Скачай [`AVEN-ZAPRET.exe`](https://github.com/Ezfff123znerni/AVEN-ZAPRET/releases/latest/download/AVEN-ZAPRET.exe) из раздела **Releases → Assets**. Нужна Windows x64 с .NET Framework 4.8.
2. Запусти файл и подтверди установку. Для первого запуска нужны права администратора. У EXE нет цифровой подписи. [Как проверить файл](docs/DOWNLOAD.md).
3. Включи автоматический режим или нажми **«Найти лучший обход»**, чтобы сравнить все стратегии вручную.

> При установке AVEN создаёт задачу в Планировщике Windows. Крестик сворачивает окно в трей. Чтобы полностью закрыть интерфейс, выбери «Выйти» в меню значка. [Установка и удаление](docs/GUIDE.md)

## Что внутри

| Раздел | Возможности |
| --- | --- |
| **Профили и исключения** | Сохраняй настройки разных сетей. Добавляй программы в исключения по одной или сразу все совпадения из поиска. |
| **Мониторинг и рейтинг** | Смотри, какие адреса отвечают, и сравнивай результаты последних проверок. |
| **Автозапуск** | Запускай сохранённый вариант сразу или подбирай лучший при старте компьютера. |
| **Обновления** | AVEN загружает совместимые выпуски Flowseal. Новые версии самого интерфейса выходят в [Releases](https://github.com/Ezfff123znerni/AVEN-ZAPRET/releases). |
| **Прокси Windows** | AVEN предупреждает о включённом ручном прокси. Отключить его можно одним нажатием. |

<details>
<summary><b>Посмотреть исключения, мониторинг, быстрые команды и предупреждение о прокси</b></summary>

### Исключения в [версии 1.6.3](docs/RELEASE-1.6.3.md)

В разделе «Из запущенных» введи название один раз. Нажимай плюсы у нужных программ или выбери «Добавить все». Галочки отмечают уже добавленные пути.

![Поиск нескольких приложений в списке запущенных](docs/images/exclusions.png)

### Мониторинг

Здесь показано время HTTPS-ответа сайтов. Оно не измеряет пинг в голосовом канале Discord или скорость загрузки видео. На скриншотах использованы тестовые данные.

![История проверок YouTube и Discord](docs/images/monitor.png)

### Быстрые команды

Нажми <kbd>Ctrl</kbd> + <kbd>K</kbd> и начни вводить название команды, профиля или стратегии.

![Поиск по командам AVEN](docs/images/commands.png)

### Ручной прокси

Кнопка «Отключить прокси» меняет настройку Windows для текущей учётной записи. Это может повлиять и на другие приложения. Адрес, порт и список исключений сохраняются.

![Уведомление с кнопкой отключения прокси Windows](docs/images/proxy.png)

</details>

<img align="right" src="docs/images/flame.gif" width="106" alt="Огонёк меняет цвет, улыбается и подмигивает">

### Познакомься с Огоньком

Погладь его курсором или нажми четыре раза подряд. В разделе «Огонёк» можно выбрать цвет, примерить аксессуары и сохранить набор стикеров.

[Помощь](docs/SUPPORT.md) · [Сборка из исходников](docs/BUILD.md) · [Сообщить об ошибке](https://github.com/Ezfff123znerni/AVEN-ZAPRET/issues/new/choose) · [Discord](https://discord.gg/grNbCaGdxJ)

<br clear="right">

---

**AVEN ZAPRET** основан на проекте [Flowseal](https://github.com/Flowseal/zapret-discord-youtube). [Компоненты и лицензии](THIRD-PARTY.md)

`Эффективность обхода зависит от провайдера и состояния сети.`
