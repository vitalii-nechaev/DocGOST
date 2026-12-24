# Лицензия DocGOST2

**GNU Affero General Public License, версия 3** · [Полный текст лицензии](gnu-agpl-v3.0.md) · [Оригинал на сайте GNU](https://www.gnu.org/licenses/agpl-3.0.html)

DocGOST2 — форк [vitalii-nechaev/DocGOST](https://github.com/vitalii-nechaev/DocGOST).

- Исходная программа — Copyright © 2018 Vitalii Nechaev.
- Изменения в ветке 2.x — [@onixkst](https://github.com/onixkst), 2026 г. Переработаны интерфейс, хранение проектов, импорт, вёрстка и экспорт PDF. Подробности приведены в [README](README.md#changes).

Программу можно использовать, изменять и распространять на условиях GNU AGPL v3. Сохраняйте уведомления об авторстве, текст лицензии и сведения об изменениях. Для файлов исходного проекта сохраняют силу исходные уведомления, включая разрешение использовать более поздние версии лицензии там, где оно прямо дано.

При распространении исполняемых файлов предоставьте соответствующий исходный код одним из способов, предусмотренных разделом 6. Если пользователи взаимодействуют с изменённой версией через сеть, применяются условия раздела 13 о доступе к её исходному коду.

Программа предоставляется без гарантий, включая гарантии пригодности для конкретной цели, в пределах, допускаемых применимым правом. Условия и ограничения ответственности приведены в разделах 15–17. Это краткое описание. Полные условия содержит [GNU AGPL v3](gnu-agpl-v3.0.md).

## Сторонние компоненты

У сторонних компонентов свои лицензии. Ниже перечислены основные зависимости ветки 2.x. Точные версии пакетов приложения указаны в [DocGOST2.csproj](DocGOST2.csproj).

| Компонент | Условия |
|---|---|
| [Avalonia UI](https://github.com/AvaloniaUI/Avalonia) | MIT |
| [SkiaSharp](https://github.com/mono/SkiaSharp) | MIT |
| [PDFsharp 6.2.2](https://www.nuget.org/packages/PDFsharp/6.2.2) | MIT |
| [Microsoft.Data.Sqlite](https://github.com/dotnet/efcore) | MIT |
| [SQLitePCLRaw](https://github.com/ericsink/SQLitePCL.raw) | Apache-2.0 |
| [SQLite](https://sqlite.org/copyright.html) | Общественное достояние |
| [OpenMcdf](https://github.com/openmcdf/openmcdf) | MPL-2.0 |
| [.NET Runtime](https://github.com/dotnet/runtime) | MIT и [уведомления о сторонних компонентах](https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT) |

В исходной версии использовался [iTextSharp](https://github.com/itext/itextsharp). В ветке 2.x PDF формируют SkiaSharp и PDFsharp.

## Шрифты

GOST type A (`GOST_A.TTF`) — Copyright © 1996–2015 ASCON Ltd. All Rights Reserved. Публичный архив исходников не включает этот файл. Лицензия программы не предоставляет прав на сторонние шрифты. Перед распространением шрифта или его встраиванием в PDF проверьте условия правообладателя.
