# KintoneNetLibrary

本ドキュメントは、本ライブラリの導入・活用の入口を示す README である。開発方針・主要な特徴・導入手順・代表的な利用例（サンプルコード）を短時間で理解できるように整理している。

---

## 1. はじめに（Overview）

**KintoneNetLibrary** は .NET 10 以降で動作する Kintone API クライアントである。本ライブラリは、既存の kintoneDotNET（.NET Framework 4.7.2 で開発が止まっている）に見られる制約を解消することを目的に設計された。複数の Kintone アプリを単一プログラムで扱える柔軟性と、Kintone の推奨する cursor を自動的に運用して大量データを簡潔に取得できる点を主要な特徴とする。

---

## 2. 特徴（Features） ✅

- **複数アプリを 1 プログラムで扱える柔軟な設計**
  - App 設定を app.config に固定しない。1 つの実行ファイルで複数の Kintone アプリと連携可能であり、アプリ間のデータ連携を単一プログラム内で完結できる。

- **cursor を自動運用する Find 実装**
  - Kintone が推奨する cursor を内部で自動的に運用する。開発者は cursor の存在を意識せずに大量データ取得が可能である。
  - 低レベル API（`IKintoneApi`）経由の呼び出しでも自動 cursor 利用に対応している。
  - ※注意: cursor を細かく制御したいユースケース（特殊なページングや長期保持など）には適さない場合がある。

- **選べる API スタイル（利用者レベルに応じた 3 段階）**
  - 初心者向け：モデル継承（`KintoneModelBase<TSelf>`）
  - 中級者向け：`IKintoneTypedCrudService<T>` を使用するサービス層
  - 上級者向け：低レベル API（`IKintoneApi`）を直接利用

### 利用スタイルのサンプル

- 初心者向け：モデル継承 (KintoneModelBase)

```csharp
public class CustomerModel : KintoneModelBase<CustomerModel>
{
    public override int AppId { get; init; } = 100;
    public override KintoneAccessBase Access { get; init; }
        = new ApiTokenAccess("your-domain.cybozu.com", "YOUR_API_TOKEN");

    [KintoneItem("CustomerName", KintoneFieldType.SingleLineText)]
    public string Name { get; set; } = string.Empty;
}

// service は IKintoneModelCrudService を DI で取得
var record = await CustomerModel.FindByIdAsync(service, "123");
```

- 中級者向け：IKintoneTypedCrudService

```csharp
var service = provider.GetRequiredService<IKintoneTypedCrudService<CustomerModel>>();
var query = new KintoneQuery<CustomerModel>().Where(x => x.Name == "Acme");
var list = await service.FindAsync(kintoneQuery: query);
```

- 上級者向け：IKintoneApi を直接利用

```csharp
var api = provider.GetRequiredService<IKintoneApiFactory>()
                  .Create(access, appId);
// 低レベル API は kintone の応答を JSON 文字列のまま返す
var json = await api.FindByQueryAsync<CustomerModel>("CustomerName = \"Acme\"");
```

---

## 3. インストール方法（Installation）

nuget.org のパッケージを追加する。

```bash
dotnet add package KintoneNetLibrary
```

用途に応じて、次のパッケージも利用できる。

| パッケージ | 内容 |
| --- | --- |
| [KintoneNetLibrary](https://www.nuget.org/packages/KintoneNetLibrary) | kintone の REST API を扱うクライアント（本体） |
| [KintoneNetLibrary.CodeGen](https://www.nuget.org/packages/KintoneNetLibrary.CodeGen) | アプリのフィールド定義から、モデルのコードを生成する |
| [KintoneNetLibrary.Backup](https://www.nuget.org/packages/KintoneNetLibrary.Backup) | レコードと添付ファイルのバックアップとリストア |

対応ランタイム: **.NET 10 以降**。

---

## 4. クイックスタート（Quick Start） ⚡

### 接続設定

接続先と認証情報は、モデルの `Access` と `AppId` で指定する。ライブラリは `appsettings.json` などの設定ファイルを読み込まないため、設定ファイルを使う場合は、利用側で読み込んだ値を `Access` に渡す。

- API トークン: `new ApiTokenAccess("your-domain.cybozu.com", "YOUR_API_TOKEN")`
- パスワード認証: `new UserPasswordAccess("your-domain.cybozu.com", "ログイン名", "パスワード")`

通信のタイムアウトなどは、`"Kintone"` という名前の `HttpClient` に設定する。

```csharp
services.AddHttpClient("Kintone", client => client.Timeout = TimeSpan.FromSeconds(30));
```

### 最小限のレコード取得（`KintoneModelBase` を利用）

```csharp
public class CustomerModel : KintoneModelBase<CustomerModel>
{
    public override int AppId { get; init; } = 100;
    public override KintoneAccessBase Access { get; init; }
        = new ApiTokenAccess("your-domain.cybozu.com", "YOUR_API_TOKEN");

    [KintoneItem("CustomerName", KintoneFieldType.SingleLineText)]
    public string Name { get; set; } = string.Empty;
}

// service は IKintoneModelCrudService を DI で取得
var record = await CustomerModel.FindByIdAsync(service, "123");
```

### DI コンテナの登録例

```csharp
services.AddHttpClient();
services.AddScoped<IKintoneApiFactory, KintoneApiFactory>();
services.AddScoped<IKintoneRepository, KintoneRepository>();
services.AddScoped<IKintoneModelCrudService, KintoneModelCrudService>();
services.AddScoped(typeof(IKintoneTypedCrudService<>), typeof(KintoneTypedCrudService<>));
```

### 低レベル API の最小例

```csharp
var factory = provider.GetRequiredService<IKintoneApiFactory>();
var api = factory.Create(new ApiTokenAccess("your-domain.cybozu.com", "YOUR_API_TOKEN"), appId);

var json = await api.FindByQueryAsync<CustomerModel>("order by $id asc");
```

---

## 5. 基本的な使い方（Usage Examples） 🔧

### 5.1 レコード取得（モデル継承）

```csharp
public class CustomerModel : KintoneModelBase<CustomerModel>
{
    public override int AppId { get; init; } = 100;
    public override KintoneAccessBase Access { get; init; }
        = new ApiTokenAccess("your-domain.cybozu.com", "YOUR_API_TOKEN");

    [KintoneItem("CustomerName", KintoneFieldType.SingleLineText)]
    public string Name { get; set; } = string.Empty;
}

// Id 指定で単一レコードを取得
var item = await CustomerModel.FindByIdAsync(service, "123");

// クエリで複数レコードを取得
var list = await CustomerModel.FindByQueryAsync(service, "CustomerName = \"Acme\"");
```

### 5.2 レコード登録

```csharp
var model = new CustomerModel { Name = "Acme" };
var result = await model.CreateAsync(service);
```

### 5.3 クエリ検索

```csharp
var result = await CustomerModel.FindByQueryAsync(service, "CustomerName = \"Acme\" order by $id asc");
foreach (var r in result) Console.WriteLine(r.RecordId + ": " + r.Name);
```

> 注：`FindByQueryAsync` は内部で cursor を自動運用するため、大量データも透過的に取得できる。細かい cursor 制御が必要な場合は `IKintoneApi` の直接利用を検討すること。

### 5.4 添付ファイル操作

添付ファイルのフィールドは `IList<KintoneFile>` で定義する。

```csharp
// モデルに追加するプロパティ
[KintoneItem("Attachments", KintoneFieldType.File)]
public IList<KintoneFile> Attachments { get; set; } = [];
```

```csharp
var api = factory.Create(access, appId);

// アップロードして fileKey を取得
using var stream = File.OpenRead("document.pdf");
var fileKey = await api.UploadFileAsync(stream, "document.pdf");

// レコードに紐づけて登録
var rec = new CustomerModel { Name = "WithFile", Attachments = [new KintoneFile { FileKey = fileKey }] };
await rec.CreateAsync(service);

// 読み込んだレコードの fileKey でダウンロード
var saved = await CustomerModel.FindByIdAsync(service, "123");
var bytes = await api.DownloadFileAsync(saved!.Attachments[0].FileKey);
```

### 5.5 バルク操作

```csharp
var result = await CustomerModel.CreateBulkAsync(service, items);
```

#### 更新の競合を検出する

`SendRevision` を `true` にすると、読み込み時のリビジョン番号を送信する。読み込み後に他の人がレコードを更新していた場合は、上書きせずに `Failed` に入る。既定は `false`（送信しない）。

```csharp
var record = await CustomerModel.FindByIdAsync(service, "123");
record!.Name = "変更後の名前";
record.SendRevision = true;
var result = await record.UpdateAsync(service);
```

モデルのすべてのレコードで有効にする場合は、モデル側で `public override bool SendRevision { get; set; } = true;` を定義する。

#### 必須項目を送信前に検証する

`KintoneExecutionOptions.ValidateRequiredFields` を `true` にすると、登録・更新の前に、`IsRequired = true` のフィールドが設定されているかを検証する。既定は `false`（検証しない）。

```csharp
services.Configure<KintoneExecutionOptions>(options => {
    options.ValidateRequiredFields = true;
});
```

```csharp
[KintoneItem("CustomerName", KintoneFieldType.SingleLineText, IsRequired = true)]
public string? Name { get; set; }
```

未設定の項目がある場合は、1 件も送信せずに `InvalidOperationException` になる。例外のメッセージには、何件目のレコードのどの項目かが含まれる（レコードが多い場合は先頭の 50 件まで）。

| 値 | 登録 | 更新 |
| --- | --- | --- |
| null（値のない `KintoneDateTime` などを含む） | エラー | エラーにしない（kintone の値を変更しない） |
| 空文字、空白だけの文字列 | エラー | エラー |
| 空のリスト | エラー | エラー |

- 送信前のフック（`OnBeforeCreateAsync` など）の後に検証するため、フックで補った値も反映される
- テーブルの行の中のフィールドも対象になる。更新で追加する新しい行（行 `Id` がない行）は、登録と同じ判定になる
- `IsUpload = false` のフィールドと、`Raw` で始まるメソッドは対象外
- kintone で初期値を設定しているフィールドは、値を省略すると初期値で登録される。ラジオボタンも、空文字を送ると初期値になる。初期値に任せる場合は、そのフィールドの `IsRequired` を外す
- `fieldCodes` で一部のフィールドだけを取得して更新する場合、取得していない必須の項目がモデルの初期値（`string.Empty` など）のままだとエラーになる。この場合、検証しなければ kintone に空の値が送られる

### 5.6 DI 登録例

```csharp
public static IServiceCollection AddKintoneConfig(this IServiceCollection services) {
    // HttpClient の登録
    services.AddHttpClient();
    // ApiFactory の登録
    services.AddScoped<IKintoneApiFactory, KintoneApiFactory>();
    // Repository の登録
    services.AddScoped<IKintoneRepository, KintoneRepository>();
    // CRUD Service の登録（非ジェネリック版 → static API 用）
    services.AddScoped<IKintoneModelCrudService, KintoneModelCrudService>();
    // CRUD Service の登録（ジェネリック版 → 型付き CRUD）
    services.AddScoped(typeof(IKintoneTypedCrudService<>), typeof(KintoneTypedCrudService<>));
    return services;
}
```

### 5.7 DI を使った利用例

```csharp
// 型付き CRUD サービスを使う場合
var typed = serviceProvider.GetRequiredService<IKintoneTypedCrudService<CustomerModel>>();
var query = new KintoneQuery<CustomerModel>().Where(x => x.Name == "Acme");
var customers = await typed.FindAsync(kintoneQuery: query);

// モデルの static メソッドを使う場合
var crud = serviceProvider.GetRequiredService<IKintoneModelCrudService>();
var record = await CustomerModel.FindByIdAsync(crud, "123");
```

---

## 6. 設計思想（Design Philosophy） 💡

- **拡張性を重視**：Clean Architecture に基づき、Domain / Application / Infrastructure を明確に分離している。
- **疎結合**：インターフェースを多用し、DI による差し替えが容易で単体テストが行いやすい。
- **明示的な依存**：Service Locator パターンを廃止し、CRUD メソッドは `IKintoneModelCrudService` を明示的に受け取る設計としている。
- **インターフェース分離**：`IKintoneApi` は `IKintoneRecordReadApi` / `IKintoneRecordWriteApi` / `IKintoneFileApi` / `IKintoneCursorApi` に分割され、必要な機能のみに依存できる。
- **カーソルの隠蔽**：大量データ取得における cursor の煩雑さを隠蔽し、利用者がビジネスロジックに集中できるように設計している。

---

## 7. サンプルプロジェクト（Sample Project）

リポジトリの `samples/ConsoleSample/` にコンソールアプリのサンプルを用意している。
主要な操作（レコードの登録・取得・更新・削除）と DI 構成例を確認できる。

| ファイル | 内容 |
| --------- | ------ |
| [Models/TaskModel.cs](samples/ConsoleSample/Models/TaskModel.cs) | `KintoneModelBase<T>` の実装例（フィールド定義・アクセス設定） |
| [Program.cs](samples/ConsoleSample/Program.cs) | DI 構成・CRUD 操作・型安全なクエリのサンプル |
| [appsettings.json](samples/ConsoleSample/appsettings.json) | 接続設定の記述例（このサンプルでは読み込まない） |

実行前に `Models/TaskModel.cs` のドメイン・ApiToken・AppId を実環境の値に書き換えること。

---

## 8. コマンドラインツール（Tools）

本ライブラリを使ったツールを `tools/` に用意している。ライブラリの NuGet パッケージには含まれない。

| ツール | 内容 |
| --------- | ------ |
| [kbackup](tools/kbackup/README.md) | アプリのレコードと添付ファイルのバックアップ・リストア |
| [kmodel](tools/kmodel/README.md) | アプリのフィールド定義からのモデルの生成、フィールド定義の保存と比較 |

---

## 9. 今後のロードマップ（Roadmap） 🛣️

- コマンドラインツールの `dotnet tool` での配布
- 多言語対応可能な型変換辞書の整備
- サンプルプロジェクトの拡充
- コントリビューションしやすいガイドやテンプレートの整備

---

## 10. 貢献方法（Contributing） 🤝

- Issue を立てて議論のうえ、PR を送ってください。
- コーディング規約と単体テスト、ドキュメント更新を含めた PR を歓迎します。
- 詳細は `CONTRIBUTING.md` を参照してください。

---

## 11. ライセンス（License） 📄

本ライブラリは **MIT License** の下で公開します。詳細は `LICENSE` ファイルを参照してください。

---

### 補足

本 README に不足する具体的な利用例や API リファレンスは、ソースコードの XML コメントを参照してください。
