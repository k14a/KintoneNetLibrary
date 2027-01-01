# KintoneNetLibrary.Backup

kintone アプリのレコードと添付ファイルをバックアップ・リストアするライブラリです。[KintoneNetLibrary](https://www.nuget.org/packages/KintoneNetLibrary) を使っています。

- 対象: .NET 10 以降
- レコードは JSON、添付ファイルは元のファイルのまま保存する
- フィールド定義の差異を確認してからリストアする

## インストール

```bash
dotnet add package KintoneNetLibrary.Backup
```

## 使い方

```csharp
using KintoneNetLibrary.Application.Interfaces;
using KintoneNetLibrary.Backup.Application.DTOs;
using KintoneNetLibrary.Backup.Application.Interfaces;
using KintoneNetLibrary.Backup.Domain.Enums;
using KintoneNetLibrary.Backup.Infrastructure.Services;
using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Infrastructure.Services;
using KintoneNetLibrary.Domain.Interfaces;
using KintoneNetLibrary.Infrastructure.Api;
using KintoneNetLibrary.Infrastructure.Factories;
using KintoneNetLibrary.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

// DI に登録する
var services = new ServiceCollection();
services.AddLogging();
services.AddHttpClient();
services.AddTransient<IKintoneApiFactory, KintoneApiFactory>();
services.AddTransient<IKintoneAccessFactory, KintoneAccessFactory>();
services.AddTransient<IKintoneFieldParser, KintoneFieldParser>();
services.AddTransient<IKintoneLayoutParser, KintoneLayoutParser>();
services.AddTransient<IKintoneAppMetadataApi, KintoneAppMetadataApi>();
services.AddTransient<IMetadataConverter, MetadataConverter>();
services.AddTransient<ISchemaProvider, SchemaProvider>();
services.AddTransient<IBackupService, BackupService>();
services.AddTransient<IRestoreService, RestoreService>();

using var provider = services.BuildServiceProvider();

// バックアップ
var backup = await provider.GetRequiredService<IBackupService>().RunBackupAsync(new BackupOptions {
    SubDomain = "example.cybozu.com",   // ドメイン全体を指定する
    AppId = 100,
    ApiToken = "YOUR_API_TOKEN",
    OutputPath = new DirectoryInfo("./backup"),
});

// リストア（DryRun = true では書き込まない）
var restore = await provider.GetRequiredService<IRestoreService>().RunRestoreAsync(new RestoreOptions {
    SubDomain = "example.cybozu.com",
    AppId = 100,
    ApiToken = "YOUR_API_TOKEN",
    BackupRootPath = backup.BackedUpDirectory,
    Mode = RestoreMode.Upsert,
    DryRun = true,
});
```

`Mode` の既定値は `RestoreMode.FullReplace` です。リストア先のレコードをすべて削除してから復元するため、注意してください。

| Mode | 動作 |
| ---- | ---- |
| `FullReplace` | 既存のレコードをすべて削除し、バックアップのレコードを作成する |
| `Upsert` | 同じレコード Id があれば更新し、なければ作成する |
| `Merge` | 既存のレコードは変更せず、同じレコード Id がないものだけを作成する |

作成したレコードには新しいレコード Id が付きます。

## ルックアップフィールドがあるアプリのリストア

kintone REST API の仕様により、ルックアップの設定と参照先アプリのレコードによっては、リストアが失敗します。リストアの前に、次の点を確認してください。

- ルックアップの「コピー元のフィールド」が、参照先アプリの「レコード番号」か、「値の重複を禁止する」を設定したフィールドである（[kintone REST API の共通仕様](https://cybozu.dev/ja/kintone/docs/rest-api/overview/kintone-rest-api-overview/)）。どちらでもない場合は、参照先アプリで「値の重複を禁止する」を設定してください。自動計算を設定した「文字列（1行）」フィールドの場合は、値を登録できません
- ルックアップの値と一致するレコードが、参照先アプリにある。参照先アプリもリストアする場合は、参照先を先にリストアしてください
- `ApiToken` に、リストア先と参照先の両方のアプリのトークンを、カンマ区切りで指定している（[複数の API トークンの指定](https://cybozu.dev/ja/kintone/docs/rest-api/overview/authentication/)）。参照先のトークンには、レコード閲覧の権限が必要です

ルックアップでコピーされるフィールドの値は、バックアップした時点の値ではなく、リストアした時点の参照先アプリの値になります。

「レコード番号」をコピー元にしている場合、参照先アプリを `FullReplace` でリストアするとレコード番号が変わるため、元のレコードを参照できなくなります。

「コピー元のフィールド」の設定と、参照先アプリの設定を `ApiToken` のトークンで取得できるかは、レコードを変更する前に確認します。問題がある場合は、`FullReplace` でも既存のレコードを削除せずに中止します。`ValidateOnly` や `DryRun` でも確認し、`Force = true` でも省略しません。

次の点は事前に確認しないため、注意してください。

- ルックアップの値と一致するレコードが、参照先アプリにあるか。`FullReplace` は既存のレコードをすべて削除してから登録するため、一致するレコードがないと、**既存のレコードを削除した後に失敗します**。同じアプリを参照するルックアップでは、参照先のレコードも削除されるため、特に注意してください
- `Upsert` で更新する既存のレコードのルックアップ。「コピー元のフィールド」の設定によっては、更新の途中で失敗することがあります

## ライセンス

MIT License
