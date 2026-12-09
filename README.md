<p align="center">
  <img src="docs/sweep-net.png" alt="" width="56" height="56">
</p>
<h1 align="center">Sweep-Net</h1>

Приложение для патрулирования правок в MediaWiki (FlaggedRevs) на Windows.

**[Скачать для Windows x64](https://github.com/sc113/sn-revival/releases/latest)** · [Справка](https://ru.wikipedia.org/wiki/Википедия:Sweep-Net) · [Что нового](https://github.com/sc113/sn-revival/releases)

- Потоки свежих правок, страниц на перепроверке, страниц без отметки, своего списка и вклада участника.
- Сравнение версий, предпросмотр, редактирование и отмена правок.
- Вход с учётной записью вики или паролем бота.

Для просмотра диффов нужен [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

<details>
<summary>Сборка из исходников</summary>

Нужен .NET 10 SDK.

```powershell
dotnet build sweep-net.sln -c Release
dotnet run --project tests/SweepNet.Smoke.csproj -c Release -- --live
dotnet publish src/sweepnet.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false
```

</details>

Автор оригинала — Haffman. Разработка — Solidest. Тестирование и идеи — Mitte27. [Исходный Sweep-Net](https://github.com/sweep-net-wiki/sweep-net) · [GPL-3.0](LICENSE).
