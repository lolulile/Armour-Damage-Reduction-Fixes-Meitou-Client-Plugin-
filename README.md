# [Meitou Client] Armour Damage Reduction Fixes

**Lolulile · v0.0.4 · Meitou Client v0.57.0 · Mod API 11**

[日本語](#日本語) · [Build and test](#build-and-test) · [Credits](#credits)

A Kenshi plugin for Meitou Client that fixes armour damage calculations and the display of stun damage. It reimplements three fixes from Lucius64's KenshiExtensionPlugin (KEP). KEP is not required.

- **Armour order** — Processes armour with the highest Cut Resistance Efficiency first, including in the per-part armour preview. This prevents a less efficient layer from converting damage to stun before a more efficient layer can block it.
- **Armour penetration** — Applies penetration to the stun fraction as well as cut and blunt resistance. With non-zero penetration, the resistance cap depends on how many pieces passed the coverage check for that hit (90%, 99%, 99.9% for one, two and three pieces). When cut resistance is capped, the stun fraction is scaled proportionally.
- **Full damage display** — Shows the combined blunt and stun value when the sum reaches 1, even if blunt damage alone is below 1. This display fix does not change damage taken.

For example, with zero penetration, consider a hit of 100 cut damage covered by two pieces. A has 50% cut resistance and 40% efficiency. B has 80% resistance and 90% efficiency. Processing A first gives 10 cut + 34 stun. Processing B first gives 10 cut + 14 stun. The plugin uses the latter order in both cases.

Tested with Meitou Client v0.57.0. Future client updates may change the methods patched by Harmony. Recheck compatibility after updating.

## Build and test

Use the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0) and an extracted [Meitou Client v0.57.0 win-x64 release](https://github.com/VlcekM/MeitouClient/releases/tag/v0.57.0). Run the following in PowerShell from the repository root. At the prompt, enter the directory containing `MeitouClient.dll` without surrounding quotes.

```powershell
$client = Read-Host 'Meitou Client directory'
$client = (Resolve-Path -LiteralPath $client -ErrorAction Stop).Path
foreach ($file in '0Harmony.dll','Meitou.Core.dll','Meitou.Data.dll','Meitou.Simulation.dll','MeitouClient.dll') {
    if (!(Test-Path -LiteralPath (Join-Path $client $file) -PathType Leaf)) { throw "Missing $file" }
}
dotnet build ./src/ArmourDRFixes_Meitou.csproj -c Release --disable-build-servers "-p:MeitouDir=$client"
if ($LASTEXITCODE -ne 0) { throw 'Plugin build failed' }
```

The build stages the complete mod in `artifacts/ArmourDRFixes_Meitou/`. Copy that folder to the active Kenshi `mods` directory and enable it in the Meitou launcher. Disable the earlier `ArmourCalculationFix_Meitou` if installed. The tracked `mod/` directory contains only the FCS stub and manifest. Client libraries are supplied by Meitou.

Optional regression tests, in the same PowerShell session:

```powershell
dotnet build ./tests/Verify.csproj -c Release --disable-build-servers "-p:MeitouDir=$client"
if ($LASTEXITCODE -ne 0) { throw 'Test build failed' }
dotnet ./tests/bin/Release/net11.0/Verify.dll ./artifacts/ArmourDRFixes_Meitou
if ($LASTEXITCODE -ne 0) { throw 'Verification failed' }
```

The tests load the built plugin and exercise armour calculations, previews and formatted damage text using synthetic inputs. They do not start the game or change save files.

## 日本語

Kenshiの防具によるダメージ軽減処理とスタンダメージの表示を修正するMeitou Client用プラグインです。Lucius64氏のKenshiExtensionPlugin（KEP）にあった機能を再実装しました。KEP本体の導入は不要です。

- **斬撃耐性効率**　効率の高い防具から処理し、効率の低い防具が先に斬撃をスタンダメージに変換してしまう問題を修正します。部位別の防具性能表示にも反映されます。
- **防具貫通率**　斬撃・打撃耐性とスタンへの変換率に貫通率を反映します。貫通率が0%以外の場合、カバー判定に成功した防具が1枚なら軽減率の上限は90%、2枚なら99%、3枚なら99.9%です。斬撃耐性が上限を超えるとスタンへの変換率も比例して調整されます。
- **詳細ダメージ表示（Full）**　打撃単体が1未満でも、打撃とスタンの合計が1以上なら合算値を表示します。この表示修正自体は被ダメージに影響しません。

Meitou Client v0.57.0で動作を確認しています。今後のアップデートで対象の内部処理が変わると、正常に動作しなくなる可能性があります。

### ビルドと導入

1. .NET 11 SDKとMeitou Client v0.57.0のWindows x64版を用意します。
2. リポジトリ直下でPowerShellを開き、[Build and test](#build-and-test)の最初のコードを実行します。入力欄には `MeitouClient.dll` が入ったフォルダーのパスを引用符なしで指定してください。
3. 生成された `artifacts/ArmourDRFixes_Meitou/` をフォルダーごと使用中のKenshiの `mods` にコピーし、Meitouのランチャーで有効にします。旧版の `ArmourCalculationFix_Meitou` との同時使用は避けてください。
4. 自動テストを行う場合は、同じPowerShell画面で2つ目のコードを実行します。ゲームの起動やセーブデータの操作は行いません。

## Credits

- [KenshiExtensionPlugin on Steam Workshop](https://steamcommunity.com/workshop/filedetails/?id=3638161797) by Lucius64 · [Source](https://github.com/Lucius64/KenshiExtensionPlugin) · [Reference implementation in CrossbowEx.cpp](https://github.com/Lucius64/KenshiExtensionPlugin/blob/08bb145c9b360bbfd2117c57b9104c5d2c18624e/KenshiExtensionPlugin/src/CrossbowEx.cpp) (Copyright © 2025–2026 Lucius, GPL v3)
- [Meitou Client](https://github.com/VlcekM/MeitouClient) and [Harmony](https://github.com/pardeike/Harmony)

## License

Copyright © 2027 Lolulile. This plugin is free software distributed under the [GNU General Public License, version 3](LICENSE) (SPDX `GPL-3.0-only`), without warranty. The upstream KEP reference is credited above.

本プラグインは [GNU General Public License バージョン3](LICENSE) のもとで公開しています。無保証です。
