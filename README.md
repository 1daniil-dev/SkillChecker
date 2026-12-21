<h1 align="center">SkillChecker</h1>

<p align="center">
  <img src="https://img.shields.io/github/repo-size/1daniil-dev/SkillChecker" alt="Repo size">
  <img src="https://img.shields.io/github/languages/top/1daniil-dev/SkillChecker" alt="Top language">
</p>

<p align="center">
  <img src="https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet" alt=".NET 8">
  <img src="https://img.shields.io/badge/WPF-UI-0288D1" alt="WPF">
  <img src="https://img.shields.io/badge/SQLite-EF_Core-003B57?logo=sqlite" alt="SQLite">
  <img src="https://img.shields.io/badge/xUnit-тесты-2EA44F" alt="xUnit">
</p>

**SkillChecker** — система для проведения тестирования в локальной сети. Преподаватель создаёт тесты и следит за результатами в одном окне. Учащиеся подключаются с компьютеров в классе и получают результат сразу после сдачи.

## Быстрый старт

Для сборок Windows x64, подготовленных по инструкции ниже, на обоих компьютерах нужен **.NET 8 Desktop Runtime x64**. Приложению преподавателя нужна папка с правом записи. Сохраните рядом с ним библиотеку `e_sqlite3.dll`.

1. На компьютере преподавателя запустите **SkillChecker.Teacher.exe**. На вкладке «Обзор» проверьте статус сервера и скопируйте IP-адрес и порт.
2. На вкладке «Тесты» выберите «Создать тест» или «Импорт JSON». Откройте меню «…» в строке теста. В «Настройках» задайте видимость, расписание и лимит времени. В «Предпросмотре» можно попробовать ответить и показать правильные ответы. Пробные ответы в журнал не попадают.
3. На компьютере учащегося запустите **SkillChecker.exe**. Укажите IP-адрес преподавателя, порт `9000`, ФИО и группу. Нажмите «Подключиться». Для проверки на одном компьютере используйте `127.0.0.1`.
4. Выберите тест. Во время работы можно отметить вопросы для возврата. Нажмите «Завершить тест», проверьте ответы и выберите «Отправить результат». При истечении времени клиент отправляет ответы автоматически.
5. На вкладке «Результаты» преподаватель может найти работу по ФИО, группе или названию теста. Выберите строку, чтобы открыть разбор. Для выгрузки нажмите «Экспорт в Excel» и отметьте группы. В файл войдут все работы этих групп независимо от строки поиска.

Закрытие окна преподавателя останавливает TCP-сервер. Оставьте приложение открытым до завершения всех попыток.

## Возможности

Оба приложения поддерживают светлую и тёмную темы Graphite Mint. Кнопка с солнцем или луной переключает тему. Каждое приложение запоминает свой выбор на компьютере пользователя.

| Преподаватель | Учащийся |
|---|---|
| Создание, редактирование, импорт и дублирование тестов | Выбор доступного теста и обратный отсчёт до начала |
| Предпросмотр с показом правильных ответов по запросу | Одиночный выбор, множественный выбор и текстовые ответы |
| Управление расписанием, видимостью и длительностью | Возврат к вопросам, проверка пропусков и сдача по таймеру |
| Поиск, сортировка, статистика и подробный разбор | Просмотр балла и разбор ответов после сдачи |
| Экспорт результатов выбранных групп в Excel | Управление с клавиатуры и справка по горячим клавишам |

## Как устроена система

```text
Компьютер учащегося                       Компьютер преподавателя
┌────────────────────┐                    ┌─────────────────────────────┐
│ SkillChecker.exe   │ ◄── TCP 9000 ───►  │ SkillChecker.Teacher.exe    │
│ WPF-клиент         │                    │ WPF и встроенный TCP-сервер │
└────────────────────┘                    └──────────────┬──────────────┘
                                                        │
                                               JSON и SQLite
```

Сервер передаёт вопросы без правильных ответов. После сдачи он проверяет ответы, сохраняет результат и отправляет учащемуся балл и данные для разбора. Для текстовых ответов учитываются допустимые варианты, регистр, лишние пробелы и соответствие «ё» и «е».

### Состав решения

| Проект | Назначение |
|---|---|
| [SkillChecker.Teacher](SkillChecker/SkillChecker.Teacher/) | Приложение преподавателя на WPF, редактор и экспорт через ClosedXML |
| [SkillChecker](SkillChecker/SkillChecker/) | Приложение учащегося на WPF с MVVM |
| [SkillCheckerServer](SkillChecker/SkillCheckerServer/) | Библиотека TCP-сервера, расписание и подсчёт баллов |
| [SkillChecker.Common](SkillChecker/SkillChecker.Common/) | Общие модели, правила проверки и протокол обмена |
| [SkillChecker.Data](SkillChecker/SkillChecker.Data/) | SQLite, Entity Framework Core и импорт результатов из JSON |
| [SkillChecker.Tests](SkillChecker/SkillChecker.Tests/) | Тесты xUnit для протокола, проверки ответов и импорта результатов |

### Хранение данных

В опубликованной сборке рабочие папки находятся рядом с приложением преподавателя.

| Путь | Содержимое |
|---|---|
| `Tests/` | JSON-файлы тестов и настройки в `test_settings.json` |
| `Results/` | Отдельный JSON-файл каждой сдачи |
| `Data/skillchecker.db` | База результатов и ответов |

При обновлении закройте приложение, сохраните резервную копию этих трёх папок и перенесите их вместе в папку новой сборки преподавателя. При запуске приложение добавит в SQLite результаты из JSON, которых ещё нет в базе. Повторный импорт проверяется по имени файла.

При запуске из исходников, если существует каталог `SkillChecker/SkillCheckerServer/Tests`, приложение использует папки данных в каталоге проекта сервера.

## Разработка

Для сборки нужны Windows и .NET SDK с поддержкой формата `.slnx`. Целевая платформа проектов — .NET 8. Команды выполняются из корня репозитория.

```powershell
dotnet build SkillChecker\SkillChecker.slnx
dotnet test SkillChecker\SkillChecker.Tests\SkillChecker.Tests.csproj
```

В Visual Studio откройте [SkillChecker.slnx](SkillChecker/SkillChecker.slnx). Для одновременного запуска выберите два запускаемых проекта — `SkillChecker.Teacher` и `SkillChecker`.

Для запуска из терминала выполните в двух окнах PowerShell по одной команде.

```powershell
dotnet run --project SkillChecker\SkillChecker.Teacher\SkillChecker.Teacher.csproj
dotnet run --project SkillChecker\SkillChecker\SkillChecker.csproj
```

### Сборка для Windows x64

Используйте пустые выходные каталоги. Обе команды создают сборки с установленной отдельно средой выполнения.

```powershell
dotnet publish SkillChecker\SkillChecker.Teacher\SkillChecker.Teacher.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o .\artifacts\Teacher
dotnet publish SkillChecker\SkillChecker\SkillChecker.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o .\artifacts\Client
```

Для распространения возьмите `SkillChecker.Teacher.exe` и `e_sqlite3.dll` из `Teacher`, а также `SkillChecker.exe` из `Client`. Файлы `.pdb` нужны для отладки.
