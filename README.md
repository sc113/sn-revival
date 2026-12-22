<h1 align="center"><img src="docs/sweep-net.png" alt="" width="56" height="56" align="top"><br>Sweep-Net</h1>

Приложение для патрулирования правок в MediaWiki (FlaggedRevs) на Windows.

**[Скачать для Windows x64](https://github.com/sc113/sn-revival/releases/latest)** · [Справка](https://ru.wikipedia.org/wiki/Википедия:Sweep-Net) · [Что нового](https://github.com/sc113/sn-revival/releases)

- Потоки свежих правок, страниц на перепроверке, страниц без отметки, своего списка и вклада участника.
- Сравнение версий, предпросмотр, редактирование и отмена правок.
- Вход с учётной записью вики или паролем бота.

Для просмотра диффов нужен [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

<details>
<summary>Сборка из исходников</summary>

Нужны .NET 10 SDK и, для сборки из репозитория, Git с полной историей и тегами.

```powershell
dotnet build sweep-net.sln -c Release
dotnet run --project tests/SweepNet.Smoke.csproj -c Release -- --live
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Test-Version.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1
```

Целевая версия рассчитывается автоматически по наиболее существенному изменению после последнего стабильного тега. `fix:` увеличивает PATCH, `feat:` — MINOR, `!` или `BREAKING CHANGE:` — MAJOR. Промежуточные сборки получают суффиксы `-1`, `-2` и далее, при повышении целевой версии счётчик начинается заново. Стабильный тег `vMAJOR.MINOR.PATCH` даёт версию без суффикса.

`scripts/Build.ps1` создаёт EXE и архив исходников из одного коммита в `dist/`. Версия сохраняется в архиве, поэтому `dotnet build` и `dotnet publish` работают с распакованными исходниками без Git. Стабильные теги и релизы создаются вручную после согласования выпуска.

</details>

- Автор оригинала — Haffman.
- Разработка — Solidest.
- Тестирование и идеи — Mitte27.

[Исходный Sweep-Net](https://github.com/sweep-net-wiki/sweep-net) · [GPL-3.0](LICENSE).
