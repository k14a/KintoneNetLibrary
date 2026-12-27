# TODO - コードレビュー指摘事項

コードレビュー（2026-06-04）で洗い出した問題点の一覧です。

---

## 凡例

- `[ ]` 未対応
- `[x]` 対応済み

---

## 1. Clean Architecture の依存方向違反

### 1-1. `IKintoneApiFactory`（Domain）が `KintoneApi`（Infrastructure）を直接参照している

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Domain/Interfaces/IKintoneApiFactory.cs:1`](src/KintoneNetLibrary/Domain/Interfaces/IKintoneApiFactory.cs#L1)
- **問題**: `using KintoneNetLibrary.Infrastructure.Api;` を参照し、戻り値型に具象クラス `KintoneApi` を使用している。Domain が Infrastructure 実装に依存している。
- **対応方針**: `KintoneApi` の代わりに `IKintoneApi`（Application 層）を返すよう変更する。

### 1-2. `IKintoneRepository`（Domain）が `KintoneQuery`（Application）を参照している

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Domain/Interfaces/IKintoneRepository.cs:2`](src/KintoneNetLibrary/Domain/Interfaces/IKintoneRepository.cs#L2)
- **問題**: `using KintoneNetLibrary.Application.UseCases;` を参照し、メソッド引数に `KintoneQuery<T>` を使用している。Domain が Application に依存している。
- **対応方針**: `KintoneQuery<T>` をビルドした `string` クエリを引数に取るよう変更するか、`KintoneQuery` を Domain 層に移動する。

### 1-3. `KintoneModelBase`（Domain）が `KintoneServiceLocator`（Infrastructure）を直接呼び出している

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.Crud.cs:6`](src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.Crud.cs#L6), [`src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.Crud.cs:21`](src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.Crud.cs#L21)
- **問題**: `using KintoneNetLibrary.Infrastructure.Helpers;` を参照し、Service Locator パターンで Infrastructure のサービスを取得している。Domain が Infrastructure に依存している。
- **対応方針**: 下記「設計問題」の Service Locator 廃止と合わせて対応する（→ 項目 3-1）。

### 1-4. `KintoneModelBase`（Domain）が `NameConvertor`（Infrastructure）を参照している

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.cs:3`](src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.cs#L3)
- **問題**: `using KintoneNetLibrary.Infrastructure.Converters;` を参照している。
- **対応方針**: `NameConvertor` クラスを Domain または共通層に移動するか、Domain 側に抽象化（インターフェース）を置く。

---

## 2. 命名規則の問題

### 2-1. `NameConvertor` のスペルミス

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Domain/Entities/NameConverter.cs`](src/KintoneNetLibrary/Domain/Entities/NameConverter.cs)
- **問題**: クラス名が `NameConvertor`（誤り）。他の Converter クラスはすべて `Converter`（正しいスペル）を使用している。
  - 正しい例: `KintoneRecordConverter`, `KintoneValueConverter`, `KintoneContentConverter`, `KintoneErrorConverter`, `TimeOnlyJsonConverter`
- **対応方針**: `NameConvertor` → `NameConverter` にリネームし、ファイル名も合わせて変更する。

### 2-2. `KintoneModelBase.Crud.cs` の変数名スペルミス

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.Crud.cs:343`](src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.Crud.cs#L343), [`src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.Crud.cs:387`](src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.Crud.cs#L387)
- **問題**: ローカル変数名が `keyTYpe`（大文字 Y は誤り）。
- **対応方針**: `keyTYpe` → `keyType` に修正する。

---

## 3. 設計上の問題

### 3-1. Service Locator パターンの使用（アンチパターン）

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Infrastructure/Helpers/KintoneServiceLocator.cs`](src/KintoneNetLibrary/Infrastructure/Helpers/KintoneServiceLocator.cs), [`src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.Crud.cs`](src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.Crud.cs)
- **問題**: Domain エンティティ（`KintoneModelBase<TSelf>`）内で `KintoneServiceLocator.Resolve<T>()` を直接呼び出している。依存性が隠蔽され、テスト困難・初期化順序依存が生じる。
- **対応方針**: エンティティから CRUD 操作を分離し、アプリケーションサービス（またはコンストラクタ注入）経由で呼び出す設計に変更する。

#### 3-1. 設計変更の概要

**問題**: `KintoneModelBase` の CRUD メソッドが `KintoneModelContext`（Domain 層のグローバル静的リゾルバー）経由でサービスを取得しており、依存が隠蔽されている。

**方針**: 全 CRUD メソッドに `IKintoneModelCrudService service` パラメーターを追加し、呼び出し側が明示的にサービスを渡す設計に変更する（Service Locator → Explicit Dependency）。

```csharp
// 変更前
await model.SaveAsync();
await BookModel.FindAllAsync();

// 変更後
await model.SaveAsync(service);
await BookModel.FindAllAsync(service);
```

**変更ファイル**:

- `Domain/Entities/KintoneModelBase.Crud.cs` — 全メソッドに `service` パラメーターを追加、`Service` プロパティ削除
- `Domain/Common/KintoneModelContext.cs` — 削除
- `Infrastructure/Helpers/KintoneServiceLocator.cs` — 削除（`Resolve<T>()` も未使用のため）
- テスト 5 ファイル（75 箇所）— `KintoneServiceLocator.Initialize(...)` の setup を削除し、モックを直接渡す形式に変更

### 3-2. `IKintoneApi` インターフェースが大きすぎる（ISP 違反）

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Application/Interfaces/IKintoneApi.cs`](src/KintoneNetLibrary/Application/Interfaces/IKintoneApi.cs)
- **問題**: 1 つのインターフェースに Find（型付き・Raw・Stream）/CRUD/File/Cursor の全操作が含まれており、インターフェース分離原則に反する。
- **対応方針**: 責任ごとに分割する（例: `IKintoneRecordReadApi`, `IKintoneRecordWriteApi`, `IKintoneFileApi`, `IKintoneCursorApi`）。

### 3-3. `KintoneModelCrudService.cs` のメソッドコメントと実装の不一致

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Infrastructure/Services/KintoneModelCrudService.cs:29-34`](src/KintoneNetLibrary/Infrastructure/Services/KintoneModelCrudService.cs#L29)
- **問題**: `DeleteAsync` メソッドのサマリーコメントが「既存のレコードを更新します」になっており、戻り値説明も「削除結果のインデックス情報」と「更新」が混在している。
- **対応方針**: コメントを正しく修正する（「既存のレコードを削除します」）。

### 3-4. `KintoneModelBase` に責任が集中しすぎている

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Domain/Entities/`](src/KintoneNetLibrary/Domain/Entities/) （7 ファイルに分割済みだが依然として肥大）
- **問題**: Kintoneアクセス情報の管理・CRUD操作・JSON変換・レコード構築・ユーティリティ機能が 1 つのクラスに集約されており、SRP に反する。
- **対応方針**: 段階的にリファクタリングし、CRUD 操作は外部サービスに委譲する（→ 項目 3-1 と連動）。

#### 3-4. 設計変更の概要

**現状**: `KintoneModelBase.JsonLoader.cs` および `KintoneSubTableBase.cs` が
`KintoneValueConverter`（Infrastructure）を参照しており、Clean Architecture の依存方向に違反している。

**方針**: `KintoneValueConverter` を `Infrastructure/Converters/` から `Domain/Entities/` へ移動する
（1-4 での `NameConverter` 移動と同様の対応）。

**変更ファイル**:

- `Domain/Entities/KintoneValueConverter.cs` — 新規作成（移動）、namespace を `Domain.Entities` に変更
- `Infrastructure/Converters/KintoneValueConverter.cs` — 削除
- `Domain/Entities/KintoneModelBase.JsonLoader.cs` — `using` を Infrastructure → Domain に変更
- `Domain/Entities/KintoneSubTableBase.cs` — 同上
- `Infrastructure/Converters/KintoneRecordConverter.cs` — 同上

**備考**: 現在の 7 partial ファイル構成（Crud / Conversion / Hooks / JsonLoader / RecordBuilder / Utility）は
SRP の段階的分離として適切であり、これ以上の責任分離は破壊的変更を伴うため今回は対象外とする。

---

## 4. 重複コード

### 4-1. `BulkAsync` / `SingleAsync` の実装パターンが重複している

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.Crud.cs`](src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.Crud.cs)
- **問題**: `CreateBulkAsync`/`CreateSingleAsync`、`UpdateBulkAsync`/`UpdateSingleAsync`、`DeleteBulkAsync`/`DeleteSingleAsync`、`SaveBulkAsync`/`SaveSingleAsync`、`SaveWithRetryBulkAsync`/`SaveWithRetrySingleAsync` で、「Single 版は Bulk 版をループで呼ぶ」という同じパターンが 5 回繰り返されている。
- **対応方針**: プライベートヘルパー `RunSingleWriteAsync`（書き込み系4種）と `RunSingleDeleteAsync<TItem>`（削除系2種）に集約した。あわせて `KintoneDeleteResult` に `Merge` メソッドを追加。

### 4-2. 各 `BulkAsync` と `SingleAsync` 内での `KintoneServiceLocator.Resolve` の重複呼び出し

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.Crud.cs`](src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.Crud.cs)
- **問題**: 全 static メソッドがそれぞれ `KintoneServiceLocator.Resolve<IKintoneModelCrudService>()` を呼び出している（インスタンスメソッドは `this.Service` プロパティを使用）。
- **対応方針**: 項目 3-1 にて `KintoneServiceLocator` を削除し、明示的サービス引数に変更済みのため解消。

---

## 5. その他

### 5-1. `FindByKeyAsync` / `FindByKeysAsync` でリフレクションを多用している

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.Crud.cs`](src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.Crud.cs)
- **問題**: キーフィールドへのアクセスにリフレクションを多用しており、型安全性が低く、パフォーマンス・可読性に懸念がある。
- **対応方針**: `abstract BuildKeyQuery()` の代わりに、呼び出し側が明示的にキーセレクターを渡す型安全な形式（`Expression<Func<TSelf, TKey>> keySelector`）に変更した。`CreateFieldSelector`・`ConvertExpression` ヘルパーおよび `using System.Reflection;` を削除。テストも更新し、`IsKey` 属性バリデーション系のテストを削除した。

### 5-2. `IKintoneRepository` の戻り値が `string` で型安全でない

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Domain/Interfaces/IKintoneRepository.cs`](src/KintoneNetLibrary/Domain/Interfaces/IKintoneRepository.cs)
- **問題**: CRUD・Find 系メソッドがすべて `Task<string>` / `Task<string?>` を返しており、JSON 文字列をそのまま戻り値としている。型安全性がなく、呼び出し側でのデシリアライズが必要になる。
- **対応方針**: 設計上の意図的仕様のため**コード変更なし**。`IKintoneRepository` はローレベルAPIとして生JSONを返し、独自JSONパーサーを使いたい利用者向けに提供する。型付き結果が必要な場合は `KintoneTypedCrudService` 等のハイレベルAPIを使用する。

---

## 6. KintoneNetLibrary.Backup プロジェクトのレビュー（2026-06-06）

### 6-A. Clean Architecture 依存方向違反

#### 6-A-1. `BackupService` / `RestoreService` が `KintoneApi`（具象クラス）を直接 `new` している

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs:114`](src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs#L114), [`src/KintoneNetLibrary.Backup/Infrastructure/Services/RestoreService.cs:126`](src/KintoneNetLibrary.Backup/Infrastructure/Services/RestoreService.cs#L126)
- **問題**: `EnsureApiInitialized()` 内で `new KintoneApi(...)` を直接呼び出している。Infrastructure 実装への具体的な依存が生じており、テストが困難。
- **対応方針**: `IKintoneApiFactory` 等のインターフェースを通じてAPIインスタンスを取得するか、コンストラクタで `IKintoneApi` を受け取るよう変更する。

#### 6-A-2. `BackupService` / `RestoreService` が `KintoneAppMetadataApi`（具象クラス）を直接 `new` している

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs:651`](src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs#L651), [`src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs:699`](src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs#L699), [`src/KintoneNetLibrary.Backup/Infrastructure/Services/RestoreService.cs:602`](src/KintoneNetLibrary.Backup/Infrastructure/Services/RestoreService.cs#L602)
- **問題**: メソッド内で `new KintoneAppMetadataApi(...)` を直接生成している。`SaveFieldSchemaAsync` / `SaveLayoutSchemaAsync` / `ValidateSchemaAsync` それぞれで重複生成しており、テスト・差し替えが困難。
- **対応方針**: `ISchemaProvider` を拡張するか、`KintoneAppMetadataApi` 用のインターフェースをコンストラクタ注入に変更する。

#### 6-A-3. `RestoreOptions` が `KintoneNetLibrary.Domain.Common.KintoneConstants` を直接参照している

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Application/DTOs/RestoreOptions.cs:3`](src/KintoneNetLibrary.Backup/Application/DTOs/RestoreOptions.cs#L3)
- **問題**: Backup プロジェクトの Application 層 DTO がメインプロジェクトの Domain 層に依存しており、`KintoneConstants.KintoneLimit` を `BatchSize` のデフォルト値として使用している。
- **対応方針**: Backup プロジェクト内に定数を定義するか、デフォルト値をリテラルで記述する（`= 100` 等）。

### 6-B. 設計上の問題

#### 6-B-1. `IBackupService.Options` / `IRestoreService.Options` がインターフェースで `{ get; set; }` として公開されている

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Application/Interfaces/IBackupService.cs:17`](src/KintoneNetLibrary.Backup/Application/Interfaces/IBackupService.cs#L17), [`src/KintoneNetLibrary.Backup/Application/Interfaces/IRestoreService.cs:17`](src/KintoneNetLibrary.Backup/Application/Interfaces/IRestoreService.cs#L17)
- **問題**: オプションが実行後も外部から変更可能で、サービスの状態管理が呼び出し側に依存してしまう。
- **対応方針**: `RunBackupAsync(BackupOptions options)` のようにメソッド引数として渡すか、コンストラクタで受け取る形にする。

#### 6-B-2. `BackupService.BackupRoot` が `public` になっている

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs:44`](src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs#L44)
- **問題**: `BackupRoot` は `IBackupService` に含まれない内部実装の詳細であるにもかかわらず `public` で公開されている。
- **対応方針**: `private` に変更する。

#### 6-B-3. `BackupService` のインスタンス状態が `RunBackupAsync()` 複数回呼び出しでリセットされない

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs`](src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs)
- **問題**: `_partIndex`・`_api`・`BackupRoot` 等がインスタンス状態として保持されており、2回目の `RunBackupAsync()` 呼び出し時に `_partIndex` がリセットされず重複ファイル名が生成される可能性がある。
- **対応方針**: `RunBackupAsync()` 冒頭でインスタンス状態を初期化する、またはサービスを都度 new するよう DI を構成する。

#### 6-B-4. `RestoreService._result` がインスタンス変数で複数回呼び出し時に累積する

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Infrastructure/Services/RestoreService.cs:37`](src/KintoneNetLibrary.Backup/Infrastructure/Services/RestoreService.cs#L37)
- **問題**: `private readonly RestoreResult _result = new();` がインスタンスフィールドのため、`RunRestoreAsync()` を2回呼ぶと `AddedRecords` 等が前回結果に加算される。
- **対応方針**: `_result` を `RunRestoreAsync()` のメソッドローカル変数にする。

#### 6-B-5. `Options = default!` による null 安全性の偽装

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs:43`](src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs#L43), [`src/KintoneNetLibrary.Backup/Infrastructure/Services/RestoreService.cs:51`](src/KintoneNetLibrary.Backup/Infrastructure/Services/RestoreService.cs#L51)
- **問題**: `Options` が実質 `null` の状態で `EnsureApiInitialized()` 以外の箇所からアクセスされると `NullReferenceException` が発生する。
- **対応方針**: 6-B-1 の対応（コンストラクタ注入 or メソッド引数化）で根本解消する。

#### 6-B-6. `PrepareBackupDirectories()` が `this.Options.OutputPath` を副作用で書き換えている

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs:198`](src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs#L198)
- **問題**: `this.Options.OutputPath = new DirectoryInfo(backupRoot);` により、呼び出し元が渡した設定オブジェクトを実行中に上書きしている。`BackupOptions.OutputPath` は `{ get; set; }` のため可能だが、外部から見えない副作用になっており予期しにくい。
- **対応方針**: バックアップ先の実際のパスは戻り値として返し、`Options.OutputPath` は書き換えない。

### 6-C. デッドコード（未使用メソッド）

#### 6-C-1. `BackupService` に未使用メソッドが複数存在する

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs`](src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs)
- **問題**: 以下のメソッドは `RunBackupAsync()` から呼び出されておらず、デッドコードになっている。
  - `FetchRecordsAsStreamAsync`（line 210）
  - `CountRecordsInStreamAsync`（line 228）
  - `SaveSplitJsonFilesFromStreamAsync`（line 274）
  - `DownloadFilesWithResultFromStreamAsync`（line 433）
  - `ExtractFileInfos`（line 461）
  - `DownloadSingleFileAsync`（line 517）
  - `ExtractJsonObject`（line 532）
- **対応方針**: 不要なメソッドを削除する。将来的に必要な場合はその時点で実装する。

### 6-D. バグ・エラーハンドリング

#### 6-D-1. `DownloadFilesAsync` が失敗時に `FileFailedCount` をインクリメントしていない

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs:421`](src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs#L421)
- **問題**: ダウンロード失敗時にログのみで `result.FileFailedCount++` をしていないため、`BackupResult.FileFailedCount` が常に 0 のまま返される。
- **対応方針**: `catch` ブロック内で `result.FileFailedCount++` を追加する。ただし `result` への参照を `DownloadFilesAsync` に渡す必要がある。

#### 6-D-2. `RunBackupAsync` の `catch` でスタックトレースが記録されていない

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs:88`](src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs#L88)
- **問題**: `result.Errors.Add(ex.Message)` のみで、スタックトレースがログにも結果にも残らない。障害調査が困難になる。
- **対応方針**: `this._logger?.LogError(ex, "バックアップ中にエラーが発生しました")` を追加する。

#### 6-D-3. `DeleteAllRecordsAsync` が `RawFindAllAsync` で全件一括取得している

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Infrastructure/Services/RestoreService.cs:657`](src/KintoneNetLibrary.Backup/Infrastructure/Services/RestoreService.cs#L657)
- **問題**: `RawFindAllAsync(fieldCodes: ["$id"])` で全レコードの ID を一度にメモリに展開している。レコード数が多い場合にメモリを大量消費する。
- **対応方針**: カーソル API（`StreamRecordsAsync` 等）を使ってページ単位で取得・削除する。

### 6-E. コメント・命名の問題

#### 6-E-1. `ValidateSchemaAsync` のコメントに誤字がある

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Infrastructure/Services/RestoreService.cs:621`](src/KintoneNetLibrary.Backup/Infrastructure/Services/RestoreService.cs#L621)
- **問題**: `// リストアリストアで扱わなすすｓすｋすスキップ` という誤字・文字化けのようなコメントが残っている。
- **対応方針**: 正しいコメント（例: `// Backup プロジェクトで扱わないフィールドタイプはスキップ`）に修正する。

#### 6-E-2. `GetPartFiles` の `<param>` コメントが引数名と不一致

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Infrastructure/Services/RestoreService.cs:181`](src/KintoneNetLibrary.Backup/Infrastructure/Services/RestoreService.cs#L181)
- **問題**: `<param name="parts">` と記述されているが、実際の引数名は `partFiles`。
- **対応方針**: `<param name="partFiles">` に修正する。

#### 6-E-3. `BackupService` コンストラクタ引数の命名が不一致

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs:26`](src/KintoneNetLibrary.Backup/Infrastructure/Services/BackupService.cs#L26)
- **問題**: プライマリコンストラクタの引数 `_accessFactory` だけ `_` プレフィックスが付いており、他の引数（`schemaProvider`、`httpClientFactory` 等）と命名規則が異なる。
- **対応方針**: `accessFactory` に統一する。

### 6-F. その他

#### 6-F-1. `BackupManifest.Options` の型が `object`

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Application/DTOs/BackupManifest.cs:63`](src/KintoneNetLibrary.Backup/Application/DTOs/BackupManifest.cs#L63)
- **問題**: `public object Options { get; set; } = default!;` のため、JSON デシリアライズ時に型情報が失われ `JsonElement` になる。再利用時にキャストが必要になる。
- **対応方針**: 専用の `BackupOptionsSnapshot` DTO 等を定義するか、`JsonElement` 型にする。

#### 6-F-2. `BackupOptions` のプロパティ mutability が不一致

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Application/DTOs/BackupOptions.cs`](src/KintoneNetLibrary.Backup/Application/DTOs/BackupOptions.cs)
- **問題**: 大半のプロパティは `{ get; init; }` だが、`Pretty`・`EscapeUnicode`・`SplitSize`・`OutputPath` だけが `{ get; set; }` になっており、一貫性がない。
- **対応方針**: `OutputPath` は 6-B-6 の対応で書き換え不要にし、`Pretty`・`EscapeUnicode`・`SplitSize` も `init;` に統一する。

#### 6-F-3. `RemoveRecordIdFields` の再帰が SUBTABLE 以外にも適用されている

- [x] **対象ファイル**: [`src/KintoneNetLibrary.Backup/Infrastructure/Services/RestoreService.cs:462`](src/KintoneNetLibrary.Backup/Infrastructure/Services/RestoreService.cs#L462)
- **問題**: `else` ブランチで SUBTABLE 以外の `JsonObject` フィールドにも再帰的に `RemoveRecordIdFields` を呼び出しているが、通常の Kintone フィールド（`{"type": "...", "value": "..."}` 構造）は `$id` を持たないため無駄な再帰が発生している。
- **対応方針**: 再帰は SUBTABLE のみに限定する（`else` ブランチを削除）。

---

## 7. KintoneNetLibrary.CodeGen プロジェクトのレビュー（2026-06-06）

### 7-A. Clean Architecture 依存方向違反

#### 7-A-1. `CSharpCodeEmitter` / `PythonCodeEmitter` が `SystemDateTimeProvider`（Infrastructure）を直接 `new` している

- [x] **対象ファイル**: [`src/KintoneNetLibrary.CodeGen/Application/Emitters/CodeEmitter.CSharp.cs:36`](src/KintoneNetLibrary.CodeGen/Application/Emitters/CodeEmitter.CSharp.cs#L36), [`src/KintoneNetLibrary.CodeGen/Application/Emitters/CodeEmitter.Python.cs:32`](src/KintoneNetLibrary.CodeGen/Application/Emitters/CodeEmitter.Python.cs#L32)
- **問題**: `clock ?? new SystemDateTimeProvider()` と、Application 層のエミッターが `KintoneNetLibrary.Infrastructure.Helpers`（Infrastructure 層）に直接依存している。
- **対応方針**: DI 側で `IDateTimeProvider` のデフォルト実装を登録するか、CodeGen プロジェクト内に実装を移動する。

### 7-B. 設計上の問題

#### 7-B-1. `ISchemaProvider.SetDomain` がインターフェースをステートフルにしており、実装と矛盾している

- [x] **対象ファイル**: [`src/KintoneNetLibrary.CodeGen/Application/Interfaces/ISchemaProvider.cs:23`](src/KintoneNetLibrary.CodeGen/Application/Interfaces/ISchemaProvider.cs#L23), [`src/KintoneNetLibrary.CodeGen/Infrastructure/Services/SchemaProvider.cs:48-55`](src/KintoneNetLibrary.CodeGen/Infrastructure/Services/SchemaProvider.cs#L48)
- **問題**: `GetMetadataAsync(domain, ...)` は引数 `domain` を受け取るのに `this._domain is null` をチェックして例外を投げる。`this._domain` は実際には使っておらず、`SetDomain` を呼ばないと引数 `domain` があっても常に例外になる。
- **対応方針**: `SetDomain` を廃止し、引数 `domain` をそのまま利用する形に統一する。`ISchemaProvider` からも `SetDomain` を除去する。

#### 7-B-2. `ICodeEmitter.SetNameConverter` の設計により、異なる `nameConverter` での再利用が無視される

- [x] **対象ファイル**: [`src/KintoneNetLibrary.CodeGen/Infrastructure/Factories/CodeEmitterFactory.cs:22`](src/KintoneNetLibrary.CodeGen/Infrastructure/Factories/CodeEmitterFactory.cs#L22), [`src/KintoneNetLibrary.CodeGen/Application/Emitters/CodeEmitter.CSharp.cs:44`](src/KintoneNetLibrary.CodeGen/Application/Emitters/CodeEmitter.CSharp.cs#L44)
- **問題**: `SetNameConverter` 内で `this._converter ??= converter` のため、2回目以降の `Create(lang, nameConverter)` 呼び出しで `nameConverter` が無視される。Factory が同一インスタンスを辞書で保持し使い回しているため。
- **対応方針**: Factory の `Create` でエミッターを都度生成するか、コンストラクタで `INameConverter` を受け取る設計に変更する。

### 7-C. バグ・論理エラー

#### 7-C-1. `CSharpNameConverter.Dictionary`（日本語→英語変換辞書）がデッドコード

- [x] **対象ファイル**: [`src/KintoneNetLibrary.CodeGen/Application/Emitters/NameConverter.CSharp.cs:16`](src/KintoneNetLibrary.CodeGen/Application/Emitters/NameConverter.CSharp.cs#L16), [`src/KintoneNetLibrary.CodeGen/Application/Emitters/NameConverter.CSharp.cs:103`](src/KintoneNetLibrary.CodeGen/Application/Emitters/NameConverter.CSharp.cs#L103)
- **問題**: `Convert` 内で `SanitizeFieldCode` により日本語が `_` に置換された後の `codeName`（PascalCase 済み）で辞書を引いているため、日本語キー（"顧客"、"担当者" 等）とマッチする機会がなく、辞書が事実上機能していない。
- **対応方針**: 辞書の参照を `SanitizeFieldCode` 前の元の `label` に対して行うよう修正する。

#### 7-C-2. `CSharpTypeMapper.MapPure` で `OrganizationSelect` と `GroupSelect` の型マッピングが逆

- [x] **対象ファイル**: [`src/KintoneNetLibrary.CodeGen/Application/Emitters/TypeMapper.CSharp.cs:141`](src/KintoneNetLibrary.CodeGen/Application/Emitters/TypeMapper.CSharp.cs#L141)
- **問題**: `OrganizationSelect → List<GroupInfo>` / `GroupSelect → List<OrganizationInfo>` となっており逆（`OrganizationSelect` は組織選択なので `OrganizationInfo`、`GroupSelect` はグループ選択なので `GroupInfo` が正しい）。
- **対応方針**: 型マッピングを正しい順序に修正する。

### 7-D. コード品質・その他

#### 7-D-1. `MetadataConverter` のサブフィールド検索が O(n²)

- [x] **対象ファイル**: [`src/KintoneNetLibrary.CodeGen/Infrastructure/Services/MetadataConverter.cs:71`](src/KintoneNetLibrary.CodeGen/Infrastructure/Services/MetadataConverter.cs#L71)
- **問題**: `subMeta.SubFields!.Any(sf => sf.FieldCode == f.Code)` と `subMeta.SubFields!.First(sf => sf.FieldCode == f.Code)` を各サブフィールドで繰り返し呼び出しており O(n²) の処理になっている。
- **対応方針**: `subMeta.SubFields.ToDictionary(sf => sf.FieldCode)` で事前に辞書化し O(n) に改善する。

#### 7-D-2. `CSharpNameConverter.IsCSharpKeyword` で毎回配列を生成している

- [x] **対象ファイル**: [`src/KintoneNetLibrary.CodeGen/Application/Emitters/NameConverter.CSharp.cs:154`](src/KintoneNetLibrary.CodeGen/Application/Emitters/NameConverter.CSharp.cs#L154)
- **問題**: `new[] { ... }.Contains(name)` で毎回配列を生成している。
- **対応方針**: `private static readonly HashSet<string>` のフィールドに変更する。

#### 7-D-3. `PythonCodeEmitter` のコメントアウトコード残存・命名規則違反・未使用変数

- [x] **対象ファイル**: [`src/KintoneNetLibrary.CodeGen/Application/Emitters/CodeEmitter.Python.cs:23`](src/KintoneNetLibrary.CodeGen/Application/Emitters/CodeEmitter.Python.cs#L23)
- **問題**:
  - コンストラクタ引数のコメントアウトが残存している（`// INameConverterFactory converterFactory,` 等）
  - フィールド `_invalid_field_name` がスネークケースで C# 命名規則に違反（`_invalidFieldName` が正しい）
  - `GenerateHeader` で `appName` を計算しているが実際には使っておらず、旧コードがコメントアウトのまま残存している
- **対応方針**: 未使用コードの削除、命名規則の統一、未使用変数の除去。

---

## 8. KintoneNetLibrary.Tests ユニットテスト修正（2026-06-06）

統合テスト分離作業（`KintoneNetLibrary.IntegrationTests` プロジェクト新設）により、以前は TestConfig.json 不在でアセンブリがクラッシュして隠れていた既存の失敗 52 件が表面化した。以下はその分類と対応方針。

### 8-A. Castle.DynamicProxy: `internal SampleModel` と `Mock<ILogger>` の非互換

- [x] **対象ファイル**:
  - [`tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceDeleteTests.cs`](tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceDeleteTests.cs)（全件）
  - [`tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceCreateTests.cs`](tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceCreateTests.cs)（`CreateAsyncWhenBulkFailsLogsWarningMessage`）
  - [`tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceUpdateTests.cs`](tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceUpdateTests.cs)（ログ検証 2 件）
  - [`tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceFindTests.cs`](tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceFindTests.cs)（エラー系 2 件）
  - [`tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceSaveTests.cs`](tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceSaveTests.cs)（ログ検証系）
- **問題**: 各テストファイル内の `SampleModel` / `SampleModel2` が `internal class` であるため、Moq（Castle.DynamicProxy）が `ILogger<KintoneTypedCrudService<SampleModel>>` のプロキシを生成できない。`Microsoft.Extensions.Logging.Abstractions` が strong-named アセンブリなため `InternalsVisibleTo` 宣言が必要。

  ```text
  Can not create proxy for type ILogger`1[...SampleModel...] because type SampleModel
  is not accessible. Make it public, or internal and mark your assembly with
  [assembly: InternalsVisibleTo("DynamicProxyGenAssembly2, PublicKey=...")]
  ```

- **対応方針**: テストプロジェクトに `AssemblyInfo.cs` を追加し、以下を宣言する。

  ```csharp
  [assembly: InternalsVisibleTo("DynamicProxyGenAssembly2, PublicKey=0024000004800000940000000602000000240000525341310004000001000100c547cac37abd99c8db225ef2f6c8a3602f3b3606cc9891605d02baa56104f4cfc0734aa39b93bf7852f7d9266654753cc297e7d2edfe0bac1cdcf9f717241550e0a7b191195b7667bb4f64bcb8e2121380fd1d9d46ad2d92d2d15605093924cceaf74c4861eff62abf69b9291ed0a340e113be11e6a7d3113e92484cf7045cc7")]
  ```

### 8-B-1. `ParseCreatedRecords` の JSON 形式不一致（実装バグ）

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Infrastructure/Helpers/KintoneResponseParser.cs:31`](src/KintoneNetLibrary/Infrastructure/Helpers/KintoneResponseParser.cs#L31), [`src/KintoneNetLibrary/Domain/Entities/KintoneRecordIndexesResponse.cs`](src/KintoneNetLibrary/Domain/Entities/KintoneRecordIndexesResponse.cs)
- **問題**: `ParseCreatedRecords` が `KintoneRecordIndexesResponse`（`{"records":[{"id":"...","revision":"..."},...]}`）でパースしているが、Kintone Create API（`POST /k/v1/records.json`）の実際のレスポンスは `{"ids":[...],"revisions":[...]}` 形式。テストモックは正しい形式を返しているが実装が対応できていない。
  - 影響テスト: `CreateAsyncWithValidRecordsReturnsSucceededResult`（期待 10 件 → 実際 0 件）、`CreateAsyncWhenKintoneExceptionOccursAndRetrySucceedsAddsToSucceeded`、`CreateAsyncWhenBulkFailsAndSingleRetrySucceedsAllRecordsAddedToSucceeded`、`CreateAsyncWhenRevisionIsInvalidSetsDefaultRevision`、`CreateAsyncWhenResponseHasNullOrEmptyIdsSetsEmptyStringToId` 等
- **対応方針**: `ParseCreatedRecords` を `{"ids":[...],"revisions":[...]}` 形式に対応するよう修正する（`KintoneRecordIndexesResponse` ではなく専用パーサーを使う）。

### 8-B-2. UpdateAsync テストのモック JSON 形式不一致（テストバグ）

- [x] **対象ファイル**: [`tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceUpdateTests.cs`](tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceUpdateTests.cs), [`tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceSaveTests.cs`](tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceSaveTests.cs)
- **問題**: テストのモックが `{"ids":[...],"revisions":[...]}` を返しているが、`ParseUpdatedRecords` は Kintone Update API の実際のレスポンス形式である `{"records":[{"id":"...","revision":"..."},...]}`（`KintoneRecordIndexesResponse`）を期待している。
  - 影響テスト: `UpdateAsyncWithSingleRecordReturnsSucceededResult`、`UpdateAsyncWithMultipleRecordsReturnsAllSucceeded`、`UpdateAsyncWhenBulkFailsAndSingleRetrySucceedsRecordsAddedToSucceeded` 等
- **対応方針**: UpdateAsync・SaveAsync 系テストのモック返却 JSON を `{"records":[{"id":"...","revision":"..."},...]}` 形式に修正する。

### 8-C. DownloadFile / UploadFile: 相対 URL と `BaseAddress` 不整合

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.File.cs:158`](src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.File.cs#L158), [`src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.File.cs:209`](src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.File.cs#L209)
- **問題**: `DownloadFileAsync` / `DownloadFileStreamAsync` / `UploadFileInternalAsync` が相対 URL（`"file.json?fileKey=..."` 等）で `HttpRequestMessage` を構築するため `HttpClient.BaseAddress` が必須。テストで `MockHttpMessageHandler.ToHttpClient()` を使う際に `BaseAddress` が未設定のため `InvalidOperationException` が発生。
  - 影響テスト: `KintoneApiDownloadFileTests` の大半（15 件）、`KintoneApiFileUploadTests` の一部（4 件）
- **対応方針**: `BuildRequestUri`（絶対 URL）を使うよう実装を修正するか、失敗テストすべてに `httpClient.BaseAddress = new Uri($"https://{DummyDomain}/k/v1/")` を追加する。

### 8-D. `KintoneModelFileService` ロガー呼び出しの検証失敗

- [x] **対象ファイル**: [`tests/KintoneNetLibrary.Tests/Services/KintoneModelFileServiceTests.cs`](tests/KintoneNetLibrary.Tests/Services/KintoneModelFileServiceTests.cs)（`DownloadFilesAsyncContinuesOnDownloadError`、`DownloadFilesAsyncSkipsFilesWithEmptyFileKey`）
- **問題**: `LoggerMessage.Define` によるログ呼び出しは `ILogger.IsEnabled()` を先行チェックし、`false` が返ると `Log()` を呼ばない。Moq の `Mock<ILogger>` はデフォルトで `IsEnabled` が `false` を返すため、Moq.Verify で `0 times` になる。
- **対応方針**: テストで `mock.Setup(x => x.IsEnabled(LogLevel.Warning)).Returns(true)` 等を追加し、ログが実際に呼ばれるよう設定する。

### 8-E-1. `ValidateSubTablePropertiesWhenTypeIsValidListDoesNotThrow` — バリデーター強化との不一致

- [x] **対象ファイル**: [`tests/KintoneNetLibrary.Tests/Helpers/KintoneModelValidatorTests.cs`](tests/KintoneNetLibrary.Tests/Helpers/KintoneModelValidatorTests.cs)
- **問題**: テスト内のサブテーブル行モデル `FakeSubRow` の `ID` プロパティに `[KintoneItem]` が付与されていないため、バリデーターの強化（サブテーブル行の全プロパティに `KintoneItemAttribute` を要求）により例外が発生。

  ```text
  System.InvalidOperationException : サブテーブル行 'FakeSubRow' のプロパティ 'ID' に KintoneItemAttribute がありません。
  ```

- **対応方針**: `FakeSubRow.ID` に `[KintoneItem(...)]` を追加するか、バリデーターの対象プロパティ条件を見直す。

### 8-E-2. `FindAsyncWithSingleIDReturnsSingleRecord` — `$id` の JSON パース失敗

- [x] **対象ファイル**: [`tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceFindTests.cs`](tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceFindTests.cs)
- **問題**: テストが `JsonSerializerOptions` に `ReferenceHandler.Preserve` を設定しているため、シリアライズした JSON に `$id` メタデータが埋め込まれる。`KintoneResponseParser.ParseRecord<T>` はこれを文字列として読もうとし `JsonException` が発生。

  ```text
  The JSON value could not be converted to System.String. Path: $.$id
  ```

- **対応方針**: テストの `JsonSerializerOptions` から `ReferenceHandler.Preserve` を除去する（または `ParseRecord` を参照保持 JSON に対応させる）。

### 8-E-3. `QueryMultiSelectorAny` — クエリビルダーの `in (...)` 生成バグ

- [x] **対象ファイル**: [`tests/KintoneNetLibrary.Tests/Helpers/Queries/KintoneQueryExpressionsTests.cs:225`](tests/KintoneNetLibrary.Tests/Helpers/Queries/KintoneQueryExpressionsTests.cs#L225)（テスト側）および クエリビルダー実装
- **問題**: `MultiSelector in ("選択肢1", "選択肢2")` が生成されるべきところ、`"MultiSelector"選択肢1""選択肢2""` という不正な文字列が生成される。`in` キーワードと括弧が欠落している。
- **対応方針**: クエリビルダーの `in` 演算子（`MultiSelect` 向け）の実装を修正し、`フィールドコード in ("値1", "値2")` の形式で生成されるようにする。

---

## 9. v0.9.2 リリース目標 — CodeGen TypeScript 対応

### 9-1. `TypeScriptTypeMapper` の実装

- [ ] `TypeMapper.TypeScript.cs` を追加し `ITypeMapper` を実装する
  - フィールド型 → TypeScript 型のマッピング（日付系は `string | null`、選択肢系は `string[]` など）

### 9-2. `TypeScriptNameConverter` の実装

- [ ] `NameConverter.TypeScript.cs` を追加し `INameConverter` を実装する
  - 日本語フィールド名 → camelCase プロパティ名変換

### 9-3. `TypeScriptEmitterOptions` の実装

- [ ] `CodeEmitterOptions.TypeScript.cs` を追加する
  - `FileExtension = ".ts"`、`CommentPrefix = "//"` など

### 9-4. `TypeScriptCodeEmitter` の実装

- [ ] `CodeEmitter.TypeScript.cs` を追加し `ICodeEmitter` を実装する
  - `interface` 宣言形式でコードを生成する
  - ビルトイン型（`KintoneFile`、`KintoneUser` など）を同梱する
  - ヘッダコメントを出力する

### 9-5. `TypeMapperFactory` への登録

- [ ] [`src/KintoneNetLibrary.CodeGen/Infrastructure/Factories/TypeMapperFactory.cs`](src/KintoneNetLibrary.CodeGen/Infrastructure/Factories/TypeMapperFactory.cs) に `GenerateLanguages.TypeScript => new TypeScriptTypeMapper()` を追加する

### 9-6. テストの追加

- [ ] `KintoneNetLibrary.CodeGen.Tests` に TypeScript エミッターのスナップショットテストを追加する

---

## 10. v1.0.0 リリース目標 — NuGet 公開対応

### 10-1. csproj パッケージメタデータの設定

- [x] 各ライブラリ（KintoneNetLibrary / Backup / CodeGen）の csproj に以下を追加する
  - `<PackageId>` / `<Authors>` / `<Copyright>` / `<Description>`
  - `<PackageTags>` / `<PackageLicenseExpression>`
  - `<PackageProjectUrl>` / `<RepositoryUrl>` / `<RepositoryType>`
  - `<PackageReadmeFile>` で、各プロジェクト直下のパッケージ用の README.md を同梱する
  - 共通の項目は `src/Directory.Build.props` にまとめた

### 10-2. ターゲットフレームワークの方針決定

- [x] 1.0.0 は `net10.0` 専用とする。.NET 10 は LTS で、.NET 8 / 9 は 2026-11-10 にサポートが終了したため、README も .NET 10 以降とした（#27）。古いランタイムへの対応が必要になった場合は、次の選択肢を検討する
  - **選択肢 A**: `net8.0` (LTS) を追加して多ターゲット対応（`net8.0;net10.0`）
  - **選択肢 B**: `net8.0` 単一ターゲットにして上位互換とする
  - `LangVersion=preview` や net10.0 固有 API の使用状況を確認してから判断する

### 10-3. public API の整理

- [x] パッケージ利用者に公開すべきでないクラス・型を `internal` に絞り込む
- [x] テストプロジェクトから `internal` メンバーを参照できるよう `InternalsVisibleTo` を設定する

### 10-4. シンボルパッケージ（snupkg）の設定

- [x] `src/Directory.Build.props` に以下を追加し、デバッグ体験を向上させる

  ```xml
  <IncludeSymbols>true</IncludeSymbols>
  <SymbolPackageFormat>snupkg</SymbolPackageFormat>
  ```

### 10-5. GitHub Actions — NuGet 公開ワークフローの追加

- [x] `v*` タグ push 時に `dotnet pack` → `nuget push` するジョブを `.github/workflows/publish.yml` に追加する
- [x] nuget.org の Trusted Publishing と、GitHub の環境 `nuget`・変数 `NUGET_USER` を設定する（API キーは Secrets に置かない。手順は [CONTRIBUTING.md](CONTRIBUTING.md) を参照）

### 10-6. ライセンスファイルの確認

- [x] `LICENSE` ファイルの内容と `<PackageLicenseExpression>` の値が一致していることを確認する

---

## 11. 数値フィールドの null 送信によるクリア不可問題（2026-07-30）

利用側アプリから報告された不具合調査。数値フィールドの値を `null` にして更新しても、Kintone側の既存値（誤って書き込まれた `0` 等）がクリアされない。

### 11-1. `ToKintoneRecord()` が null フィールドを `value` キーごと省略してしまう

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.RecordBuilder.cs:74`](src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.RecordBuilder.cs#L74), [`src/KintoneNetLibrary/Domain/Common/DefaultJsonOptions.cs:26`](src/KintoneNetLibrary/Domain/Common/DefaultJsonOptions.cs#L26)
- **問題**: `record[attr.FieldCode] = new { value = fieldValueFinal };` で生成した匿名オブジェクトが、`DefaultJsonOptions.Default` の `DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull` によりシリアライズ時に `value` プロパティごと省略される。送信JSONが `"数値フィールドコード": {}` となり、Kintone REST APIの仕様上「`value`キーが存在しないフィールドは更新対象外」として扱われるため、既存値（0など）が更新されずそのまま残ってしまう。`DefaultJsonOptions.Default` はKintoneApi全体（登録・更新・レスポンスパース含む）で共有されるグローバル設定であり、`KintoneItemAttribute`（`IsUpload`/`IsDownload`/`IsKey`/`IsRequired`/`FieldType`/`IsToJson`）にはフィールド単位でこの挙動を制御する仕組みが現状ない。
- **対応方針**: `KintoneItemAttribute` にフィールド単位のオプトインフラグ（例: `ClearIfNull`、デフォルト `false`）を追加し、`ToKintoneRecord()` 内で該当フィールドが `null` かつこのフラグが `true` の場合のみ、Kintoneの数値フィールドをクリアする仕様（空文字 `""`）に沿って明示的に `value: ""` を送るよう分岐する。既存の「nullは送らず更新しない」という挙動には影響を与えない。
  - `DefaultIgnoreCondition` のグローバル変更（`Never` 化）は全モデル・全フィールドの挙動に影響し既存動作を壊すリスクがあるため非推奨。
  - **サブテーブルはスコープ外**: サブテーブル内フィールド（同ファイル48行目）にも理論上は同様の null 省略問題があるが、サブテーブル行は既存行の `id` を維持したまま部分フィールド更新する運用がなく、常に全行作り直し（削除→新規行として再作成）であるため、既存値クリアの問題は発生しない。よって本対応はトップレベルフィールドのみを対象とする。
- **実装内容**（11-2 の留意事項を反映）:
  - [`KintoneItemAttribute.cs`](src/KintoneNetLibrary/Domain/Entities/KintoneItemAttribute.cs) に `ClearIfNull { get; set; }`（デフォルト `false`）を追加。既存の `IsRequired` と同様、コンストラクタ引数ではなくプロパティのみとして追加し、位置引数呼び出しへの影響をゼロにした。
  - [`KintoneModelBase.RecordBuilder.cs`](src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.RecordBuilder.cs) の `ToKintoneRecord()` 内で、`attr.IsRequired && attr.ClearIfNull` の場合は矛盾した属性定義として `InvalidOperationException` を即座にスロー（値が null かどうかに関係なく）。
  - 同メソッド内で `fieldValueFinal is null && attr.ClearIfNull` の場合、`GetClearValue(attr.FieldType)` によりフィールドタイプに応じたクリア値を選択（`CheckBox`/`MultiSelect`/`Category`/`UserSelect`/`OrganizationSelect`/`GroupSelect`/`File` は空配列 `[]`、それ以外は空文字列 `""`）。
  - テスト: [`KintoneModelBase.RecordBuilderTests.cs`](tests/KintoneNetLibrary.Tests/Entities/KintoneModelBase.RecordBuilderTests.cs) に5件追加（ClearIfNull false/true、複数値フィールドのクリア、IsRequiredとの矛盾）。全344件（既存339件＋新規5件）成功を確認。

### 11-2. `ClearIfNull` 実装時の留意事項

- [x] **フィールドタイプごとの「クリア用の空値」表現の違いに対応する**
  - Kintone REST APIでは、単一値フィールド（数値・文字列・日付・時刻・ドロップダウン・ラジオボタン等）は `value: ""` でクリアするが、複数値フィールド（チェックボックス・複数選択・ユーザー選択・組織選択・グループ選択等）は `value: []` が必要。単純に「nullなら空文字」という分岐だけでは不十分なため、`attr.FieldType` を見て `""` か `[]` かを出し分けるロジックにする。
  - [`KintoneModelValidator.cs:183-192`](src/KintoneNetLibrary/Domain/Entities/KintoneModelValidator.cs#L183-L192) で `CheckBox`/`MultiSelect`/`Category` は既に null 不可・`IList<string>` 必須のバリデーションがあったが、`UserSelect`/`OrganizationSelect`/`GroupSelect` には同様の null ガードがなく、誤って `""` を送ってしまう懸念があったため対応済み。この3タイプは実際の運用上いずれも派生型（`KintoneOrganization`/`KintoneGroup`）ではなく基底の `KintoneUser` 型で統一的に扱われているため（[`BookModel.cs:108-119`](tests/KintoneNetLibrary.IntegrationTests/Models/BookModel.cs#L108-L119)参照）、3タイプ共通で `IList<KintoneUser>` の null 不可・型チェックを追加した（[`KintoneModelValidator.cs:195-201`](src/KintoneNetLibrary/Domain/Entities/KintoneModelValidator.cs#L195-L201)、サブテーブル行側は[302-311行目](src/KintoneNetLibrary/Domain/Entities/KintoneModelValidator.cs#L302-L311)）。これによりこれら3タイプでも `ClearIfNull` が誤発火することはなくなった。

- [x] **`IsRequired` との組み合わせを確認する**
  - `KintoneModelValidator` は `src/` 内のどこからも自動的には呼び出されておらず、利用者が明示的に呼んだ時だけ機能する opt-in の位置づけであることを確認した（[`KintoneModelValidator.cs:222-235`](src/KintoneNetLibrary/Domain/Entities/KintoneModelValidator.cs#L222-L235) の `ValidateRequiredFields` に依存できない）。そのため `IsRequired` と `ClearIfNull` の矛盾チェックをこのバリデーターに委ねるのはNG。
  - **対応方針**: 全 CRUD 経路で必ず実行される `ToKintoneRecord()`（[`KintoneModelBase.RecordBuilder.cs`](src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.RecordBuilder.cs)）内に直接ガードを実装する。`IsRequired=true` かつ `ClearIfNull=true` は「必須なのにクリア可能」という矛盾した属性定義であり、実行時の値が null かどうかに関係なく常に不正な組み合わせのため、該当プロパティを検出した時点（値の null 判定を待たず）で即座に例外を投げる。これにより opt-in バリデーターの呼び出し有無に依存せず、誤設定を初回実行時点で確実に検知できる。
  - **実装済み**: 11-1 の実装時に `ToKintoneRecord()` 内へこのガードを組み込み済み。[`KintoneModelBase.RecordBuilderTests.cs`](tests/KintoneNetLibrary.Tests/Entities/KintoneModelBase.RecordBuilderTests.cs) の `ToKintoneRecordWhenIsRequiredAndClearIfNullBothTrueThrows` で例外スローを確認済み。

- [x] **Lookup・自動計算系フィールドの扱い**
  - `Lookup`/`Calc`/`Status` 等のフィールドはプログラムからセットすることを想定しておらず、通常 `IsUpload=false` で運用する。`ToKintoneRecord()` は `IsUpload=false` のフィールドを送信対象から除外する（[`KintoneModelBase.RecordBuilder.cs:63-65`](src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.RecordBuilder.cs#L63-L65)）ため、`ClearIfNull` がこれらのフィールドに適用される場面自体が発生しない。よって実機検証・追加対応は不要と判断しクローズする。

- [x] **`KintoneItemAttribute` コンストラクタへのパラメータ追加位置**
  - 実装時に、既存の `IsRequired` がコンストラクタ引数ではなく `{ get; set; }` のみのプロパティ（属性適用時に `IsRequired = true` の名前付きプロパティ構文で設定）であることが判明。この前例に倣い、`ClearIfNull` もコンストラクタ引数に追加せずプロパティのみとした。コンストラクタのシグネチャ自体に変更がないため、位置引数呼び出しを壊すリスクは完全に排除された（当初案の「コンストラクタ末尾に追加」より安全）。

- [x] **v1.0.0 NuGet公開（→ 項目9）との兼ね合いを整理する**
  - `ClearIfNull` は public な属性プロパティ追加になるため、9-3「public APIの整理」より前に入れるか後にするか方針を決めておく必要があったが、セクション9自体が未着手のため、9系着手時にあわせて対応する。現時点での追加対応は不要。

---

## 12. 更新前の既存レコード取得で URL 長上限を超える問題（2026-12-22）

`SaveAsync` / `SaveWithRetryAsync` で、作成か更新かを判定するために更新キーで既存レコードを取得する際、件数が多いとすべてのキー値を 1 本の `in (...)` クエリにして GET の URL に載せてしまい、kintone 側で URL 長上限により切断される現象が発生した。

### 12-1. 既存レコード取得を分割して行う

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Application/UseCases/Services/KintoneTypedCrudService.cs:528`](src/KintoneNetLibrary/Application/UseCases/Services/KintoneTypedCrudService.cs#L528), [`src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.Find.cs:78`](src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.Find.cs#L78), [`src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.RawFind.cs:134`](src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.RawFind.cs#L134)
- **問題**:
  - `SplitRecordsAsync` が更新キーの値を件数に関係なく 1 本のクエリにまとめて `FindAsync(query:)` に渡していた。`RawFindBaseJsonAsync` は最初に GET で件数を取得するため、101 件以上でカーソル API に切り替わる前に URL 長上限に達する。日本語のキー値は URL エンコードで 1 文字 9 バイトになるため、さらに早く上限に達する。
  - 取得するフィールドが指定されておらず、存在確認だけなのに全フィールドを取得していた。
  - `RawFindByIdsAsync` / `RawFindByIdsAsStreamAsync` も、101 件以上の Id を 1 本の `id in (...)` クエリにして GET の件数取得に渡していた。
  - 型付きの `KintoneApi.FindByIdsAsync<T>`（`FindAsync(ids:)` や削除前の存在確認 `PrepareValidatedTargets` が使う経路）は、101 件以上で `forceCursor: true` によりカーソル API（POST）を使うため、URL 長の問題は起きない。ただし、全 Id を 1 本のクエリにしてカーソル作成のボディに入れるため、件数が非常に多い場合（数万件）の動作は保証されていない（ボディの上限は公式ドキュメントに記載がなく、カーソル作成は 5 分でタイムアウトする）。また、この経路では指定された `fieldCodes` が無視され、全フィールドを取得していた。
- **kintone の制限値の確認（公式ドキュメント: cybozu.dev）**:
  - リクエスト URL が 8KB を超えると「Request URL Too Large」エラーになる（[kintone REST API の共通仕様](https://cybozu.dev/ja/kintone/docs/rest-api/overview/kintone-rest-api-overview/) の `X-HTTP-Method-Override` の項）。
  - クエリの `in` 演算子に指定できる値の数、クエリ全体の文字数には上限の記載がない（[クエリの書き方](https://cybozu.dev/ja/kintone/docs/overview/query/)）。
  - 1 回の取得件数は既定 100 件・最大 500 件、`offset` の上限は 10,000 件（[複数のレコードを取得する](https://cybozu.dev/ja/kintone/docs/rest-api/records/get-records/)）。
  - カーソルは 1 ドメインあたり 10 個まで、有効期限は最終アクセスから 10 分、作成は 5 分でタイムアウト（[カーソルを作成する](https://cybozu.dev/ja/kintone/docs/rest-api/records/create-cursor/)）。
- **実装内容**:
  - `ChunkKeyValues` を追加し、キー値を「`KintoneLimit`（100）件以下」かつ「URL エンコード後の長さが `KintoneFindQueryMaxLength`（4000）以下」に分割するようにした（[`KintoneTypedCrudService.cs:604`](src/KintoneNetLibrary/Application/UseCases/Services/KintoneTypedCrudService.cs#L604)）。各チャンクの結果件数は 100 件以下になるため、カーソル API への切り替えも発生しない。
  - `FindExistingByKeysAsync` を追加し、取得するフィールドを更新キーのみに絞った（`$id` / `$revision` は `KintoneRequestBuilder.EnsureMinimumFields` で自動付与される）（[`KintoneTypedCrudService.cs:591`](src/KintoneNetLibrary/Application/UseCases/Services/KintoneTypedCrudService.cs#L591)）。
  - `KintoneConstants.KintoneFindQueryMaxLength`（4000）を追加した（[`KintoneConstants.cs:47`](src/KintoneNetLibrary/Domain/Common/KintoneConstants.cs#L47)）。値の数やクエリ長には公式の上限がないため、URL 長の上限 8KB を基準にした。フィールドコード（最大 128 文字）が `query` と `fields[]` の両方に入り、すべて日本語（URL エンコードで約 1.2KB）の場合でも URL 全体が約 6.5KB に収まる。
  - キー値は `Distinct` してから分割するため、分割した結果をまとめても既存レコードが重複しない。各チャンクの結果は 100 件以下となる。kintone 側でキー値が重複していて 100 件を超えた場合も、件数取得のあとカーソル API に切り替わるため全件を取得できる。
  - `FindByIdsAsync<T>` / `RawFindByIdsAsync` / `RawFindByIdsAsStreamAsync` は、101 件以上の場合に 100 件ずつ GET で取得し、`{"records":[...]}` 形式に結合して返すようにした。結合処理は `WriteMergedRecordsAsync` に共通化した（[`KintoneApi.RawFind.cs:179`](src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.RawFind.cs#L179)）。`FindByIdsAsync<T>` はカーソル API を使わなくなり、101 件以上でも `fieldCodes` が反映されるようになった。100 件分の `$id="…" or …` は URL エンコード後で約 3.5KB のため、8KB に収まる。
  - テスト: [`KintoneTypedCrudServiceSplitFetchTests.cs`](tests/KintoneNetLibrary.Tests/Services/KintoneTypedCrudServiceSplitFetchTests.cs)（分割の境界 1 / 100 / 101 / 200 / 201 件、更新キーを持つレコード 0 件、重複キー、クエリ長による分割）と [`KintoneApiRawFindByIdsChunkTests.cs`](tests/KintoneNetLibrary.Tests/Api/KintoneApiRawFindByIdsChunkTests.cs)（型付き・Raw・Stream 版の分割の境界と結合順、分割時の `fieldCodes` の付与）を追加。単体テスト全 366 件成功を確認。

### 12-2. 検索リクエストを POST（`X-HTTP-Method-Override: GET`）で送る

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.cs:208`](src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.cs#L208), [`src/KintoneNetLibrary/Infrastructure/Helpers/KintoneRequestBuilder.cs:201`](src/KintoneNetLibrary/Infrastructure/Helpers/KintoneRequestBuilder.cs#L201), [`src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.RawFind.cs`](src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.RawFind.cs), [`src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.Find.cs`](src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.Find.cs)
- **問題**: 12-1 は呼び出し側で分割する対処であり、利用者が `FindByQueryAsync` などに長いクエリを直接渡した場合は、引き続き URL 長上限に達する。
- **対応方針**: kintone REST API は、POST に `X-HTTP-Method-Override: GET` ヘッダーを付け、パラメーターを JSON のリクエストボディで送る方法に対応している。`records.json` の取得をこの方式に切り替えれば、URL 長の制限を受けなくなる。切り替え後は `KintoneFindQueryMaxLength` による長さでの分割が不要になるか、見直す。
- **実装内容**:
  - 通常のリクエストの挙動を変えないよう、組み立てた URL が `KintoneConstants.KintoneGetRequestUrlMaxLength`（7000）を超える場合だけ切り替える方式にした（常に POST にする案は、すべてのリクエストの送り方が変わるため見送った）。
  - `KintoneApi.CreateGetRecordsRequest` を追加し、`records.json` を取得する 8 か所（`Find.cs` 3 か所・`RawFind.cs` 5 か所）のリクエスト生成をこれに置き換えた。URL が長い場合は、クエリ文字列なしの URL に POST し、`X-HTTP-Method-Override: GET` を付ける。
  - `KintoneRequestBuilder.BuildGetRecordsBody` を追加し、組み立て済み URI のパラメーター（`app` / `query` / `fields` / `totalCount`）を JSON ボディに変換するようにした。`records.json` に定義されていない `limit` は送らない（→ 12-7）。
  - `KintoneFindQueryMaxLength` による保存前の分割はそのまま残した。分割すると 1 回の取得件数を 100 件以下に保てるため、カーソル API への切り替えを避けられる。
  - テスト: [`KintoneApiGetRecordsMethodOverrideTests.cs`](tests/KintoneNetLibrary.Tests/Api/KintoneApiGetRecordsMethodOverrideTests.cs)（URL が短いと GET、長いと POST + ヘッダーで、ボディに元のパラメーターが入る）と [`KintoneRequestBuilderGetRecordsBodyTests.cs`](tests/KintoneNetLibrary.Tests/Helpers/KintoneRequestBuilderGetRecordsBodyTests.cs)（`&` `=` `"` や日本語を含むクエリが元の値に戻る、`limit` は送らない）を追加。

### 12-3. `CreateInQuery` で値をエスケープしていない

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Application/UseCases/Services/KintoneTypedCrudService.cs:655`](src/KintoneNetLibrary/Application/UseCases/Services/KintoneTypedCrudService.cs#L655), [`src/KintoneNetLibrary/Domain/Common/KintoneQueryValue.cs`](src/KintoneNetLibrary/Domain/Common/KintoneQueryValue.cs)
- **問題**: 値をそのまま `"..."` で囲んでいるため、更新キーの値に `"` や `\` が含まれるとクエリが壊れる。また、`valueList.Count == -1` の判定は常に偽になり、意味がない。
- **対応方針**: `\` → `\\`、`"` → `\"` のエスケープを行う。`KintoneExpressionVisitor` など他のクエリ生成箇所とエスケープ処理を共通化することも検討する。無意味な判定は削除する。
- **実装内容**:
  - エスケープ処理を `KintoneQueryValue.Quote` として Domain 層に追加し、`CreateInQuery` と、分割時の長さの見積もり（`ChunkKeyValues`）で使うようにした。無意味な判定は削除した。
  - 他のクエリ生成箇所（公開 API）には適用していない（→ 12-7）。
  - テスト: [`KintoneQueryValueTests.cs`](tests/KintoneNetLibrary.Tests/Helpers/KintoneQueryValueTests.cs) と、[`KintoneTypedCrudServiceSplitFetchTests.cs`](tests/KintoneNetLibrary.Tests/Services/KintoneTypedCrudServiceSplitFetchTests.cs) の `SaveAsyncEscapesQuotesAndBackslashesInKeyValues` を追加。

### 12-4. 更新キーのフィールドコードが重複していると `ToDictionary` で例外になる

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Application/UseCases/Services/KintoneTypedCrudService.cs:536`](src/KintoneNetLibrary/Application/UseCases/Services/KintoneTypedCrudService.cs#L536)
- **問題**: kintone 側で更新キーのフィールドが「値の重複を禁止する」設定になっていない場合、同じキー値のレコードが複数取得され、`ToDictionary` が `ArgumentException` をスローする。
- **対応方針**: 重複を検出したら、分かりやすいメッセージの例外にするか、該当レコードを失敗として扱う。どちらにするかは要検討。
  - → 1 件の重複で大量の保存全体が止まらないよう、**該当するレコードだけを失敗として扱う**方針に決定。
- **実装内容**:
  - `SplitRecordsAsync` は既存レコードを更新キーごとにまとめ、2 件以上一致したキーのレコードは作成・更新のどちらにも回さず、失敗情報として返すようにした。`SaveAsync` / `SaveWithRetryAsync` はこれを `result.Failed` に入れる（`SaveWithRetryAsync` の再試行の対象にはならない）。
  - 失敗メッセージには、更新キーのフィールドコード・値・一致したレコードの Id を含める。件数は警告ログにも出力する。
  - テスト: [`KintoneTypedCrudServiceSplitFetchTests.cs`](tests/KintoneNetLibrary.Tests/Services/KintoneTypedCrudServiceSplitFetchTests.cs) の `SaveWhenExistingKeyIsDuplicatedFailsOnlyThoseRecords`（`SaveAsync` / `SaveWithRetryAsync` の両方）を追加。

### 12-5. `FieldCode` 未指定時のフィールドコードの解決方法が箇所によって異なる

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Domain/Entities/KintoneItemAttribute.cs:76`](src/KintoneNetLibrary/Domain/Entities/KintoneItemAttribute.cs#L76), [`src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.JsonLoader.cs:36`](src/KintoneNetLibrary/Domain/Entities/KintoneModelBase.JsonLoader.cs#L36)
- **問題**: `KintoneItemAttribute.FieldCode` は未指定のとき `""` になる。`SplitRecordsAsync` は `IsNullOrWhiteSpace` でプロパティ名に補うが、`LoadFromJsonDictionary` は `attr?.FieldCode ?? prop.Name` のため `""` のまま検索してしまう。そのため、`[KintoneItem(isKey: true)]` のようにフィールドコードを省略したキー項目は、取得結果に読み込まれず、既存レコードがあっても作成対象と判定される（12-1 のテスト作成時に判明）。
- **対応方針**: `LoadFromJsonDictionary` も `string.IsNullOrWhiteSpace(attr?.FieldCode) ? prop.Name : attr.FieldCode` にそろえる。他にも同様の箇所がないか確認する。
- **調査結果**: 書き込み側（`ToKintoneRecord`、更新リクエストの `updateKey`）やサブテーブルの読み込みも `attr.FieldCode` をそのまま使っており、`FieldCode` を省略したプロパティは `""` というフィールドコードで送信されていた。読み込みだけ直すと読み書きが食い違うため、まとめて対応した。
- **実装内容**:
  - `KintoneItemAttribute.ResolveFieldCode(PropertyInfo)` を追加した（`FieldCode` が空ならプロパティ名を返す）。
  - レコードの読み込み（`LoadFromJsonDictionary`、サブテーブル行、`KintoneRecordConverter`）、書き込み（`ToKintoneRecord`、サブテーブル行）、更新キー（`GetUpdateKeyField`、`BuildUpdateJson`、`SplitRecordsAsync`）で使うようにした。
  - 取得するフィールドの一覧（`GetKintoneFieldCodes`）とクエリの検証（`KintoneQueryValidator`）には適用していない。基底クラスの `Access` / `AppId` / `CreatedTime` / `UpdatedTime` は `FieldCode` を省略しているため、適用すると kintone に存在しないフィールドを `fields` に指定してしまう。
  - テスト: [`KintoneItemAttributeFieldCodeTests.cs`](tests/KintoneNetLibrary.Tests/Entities/KintoneItemAttributeFieldCodeTests.cs)（解決規則・読み込み・書き込み・`updateKey`）と、[`KintoneTypedCrudServiceSplitFetchTests.cs`](tests/KintoneNetLibrary.Tests/Services/KintoneTypedCrudServiceSplitFetchTests.cs) の `SaveAsyncWhenKeyFieldCodeOmittedUsesPropertyName` を追加。単体テスト全 387 件成功を確認。

### 12-6. `BuildFindRequestUri` が `$id` / `$revision` を付与していない

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Infrastructure/Helpers/KintoneRequestBuilder.cs:183`](src/KintoneNetLibrary/Infrastructure/Helpers/KintoneRequestBuilder.cs#L183), [`src/KintoneNetLibrary/Application/UseCases/Services/KintoneTypedCrudService.cs:384`](src/KintoneNetLibrary/Application/UseCases/Services/KintoneTypedCrudService.cs#L384)
- **問題**: `EnsureMinimumFields` の結果を `effectiveFields` に受け取っているが使っておらず、元の `fieldCodes` で `fields[]` を組み立てている。そのため、`fieldCodes` を指定して Id 指定で取得すると、`$id` / `$revision` が含まれない場合がある（`BuildRequestUri` 側は `effectiveFields` を使っている）。
  - 削除前の存在確認 `PrepareValidatedTargets`（[`KintoneTypedCrudService.cs:383`](src/KintoneNetLibrary/Application/UseCases/Services/KintoneTypedCrudService.cs#L383)）は `fieldCodes: ["RecordId"]` を渡している。`RecordId` は kintone のフィールドコードではなく、モデルの `$id` に対応するプロパティの名前である。そのため、2〜100 件の削除では `fields[0]=RecordId` だけを指定した GET になり、レスポンスに `$id` が含まれず、存在するレコードも「見つからない」と判定されるおそれがある（実環境では未確認）。
  - 12-1 で `FindByIdsAsync<T>` を 100 件ずつの GET に変えたため、101 件以上の削除も同じ経路を通るようになった（以前はカーソル API で全フィールドを取得していたため影響がなかった）。
- **対応方針**: `effectiveFields` を使うよう修正する。あわせて、`PrepareValidatedTargets` が渡すフィールドコードを `["$id"]` にするか、指定しないように修正する。
- **実装内容**:
  - `BuildFindRequestUri` で `effectiveFields` を使い、フィールドを指定した場合も `$id` / `$revision` を必ず付与するようにした（`BuildRequestUri` と同じ挙動）。
  - `PrepareValidatedTargets` が渡すフィールドコードを `["$id"]` に変更した。
  - テスト: [`KintoneRequestBuilderTests.cs`](tests/KintoneNetLibrary.Tests/Helpers/KintoneRequestBuilderTests.cs) の既存テストの期待値を `$revision` 付きに更新し、`$id` / `$revision` が必ず付与されることを確認するテストを 1 件追加。[`KintoneModelCrudServiceDeleteTests.cs`](tests/KintoneNetLibrary.Tests/Services/KintoneModelCrudServiceDeleteTests.cs) の部分一致テストで、存在確認に `["$id"]` が渡されることを検証するようにした。[`KintoneApiRawFindByIdsChunkTests.cs`](tests/KintoneNetLibrary.Tests/Api/KintoneApiRawFindByIdsChunkTests.cs) の期待値も `$id` / `$revision` 付きに更新。単体テスト全 367 件成功を確認。

### 12-7. クエリ生成の公開 API で値をエスケープしていない／件数取得の `limit` が無効

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Infrastructure/Helpers/KintoneExpressionVisitor.cs`](src/KintoneNetLibrary/Infrastructure/Helpers/KintoneExpressionVisitor.cs), [`src/KintoneNetLibrary/Application/UseCases/KintoneQuery.Utilities.cs`](src/KintoneNetLibrary/Application/UseCases/KintoneQuery.Utilities.cs), [`src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.RawFind.cs`](src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.RawFind.cs), [`src/KintoneNetLibrary/Infrastructure/Helpers/KintoneRequestBuilder.cs:203`](src/KintoneNetLibrary/Infrastructure/Helpers/KintoneRequestBuilder.cs#L203)
- **問題**:
  - `KintoneQuery`（`WhereEquals` / `WhereIdsEquals` / `FormatValue`）、式ツリーの変換（`KintoneExpressionVisitor`）、`RawFindByFieldAsync` も、文字列の値を `"..."` で囲むだけでエスケープしていない。値に `"` や `\` が含まれるとクエリが壊れる。
  - 件数取得のリクエストは `limit=1` を URL パラメーターで送っているが、`records.json` に `limit` パラメーターはない（`limit` はクエリ内に書く）。そのため、件数を知るだけのリクエストで最大 100 件のレコードを取得している。
- **対応方針**:
  - 12-3 の `KintoneQueryValue.Quote` を使ってエスケープする。ただし、利用者が自分でエスケープしてから渡している場合は二重にエスケープされ、挙動が変わる。破壊的変更として CHANGELOG に明記するか、10-3「public API の整理」とあわせて対応する。
  - 件数取得は、クエリに `limit 1` を付けて送る。利用者のクエリに `limit` / `offset` / `order by` が含まれる場合の扱いも検討する。
- **実装内容**:
  - `KintoneQuery`（`AddEqualityCondition` / `AddOrConditions` / `FormatValue`）、`KintoneExpressionVisitor`（定数・変数の値、`FormatValue`）、`RawFindByFieldAsync` / `RawFindByFieldAsStreamAsync`、`RawFindByIdsAsync` の Id で、`KintoneQueryValue.Quote` を使うようにした。破壊的変更として CHANGELOG の Changed に明記した。
  - `KintoneRequestBuilder.BuildCountQuery` を追加し、件数取得の 3 か所で URL パラメーターの `limit=1` をやめ、クエリに `limit 1` を付けるようにした。`totalCount` は `limit` / `offset` に関係なく全件数を返すため、件数は変わらない。
  - `order by` はそのまま `limit 1` を後ろに付けられる。利用者のクエリにすでに `limit` / `offset` がある場合は、句の重複や順序による構文エラーを避けるため、従来どおりクエリをそのまま送る。
  - テスト: [`KintoneQueryEscapeTests.cs`](tests/KintoneNetLibrary.Tests/Helpers/Queries/KintoneQueryEscapeTests.cs)、[`KintoneRequestBuilderCountQueryTests.cs`](tests/KintoneNetLibrary.Tests/Helpers/KintoneRequestBuilderCountQueryTests.cs) を追加し、[`KintoneApiGetRecordsMethodOverrideTests.cs`](tests/KintoneNetLibrary.Tests/Api/KintoneApiGetRecordsMethodOverrideTests.cs) に件数取得のクエリと `RawFindByFieldAsync` のエスケープのテストを追加。

### 12-8. 更新キーを持つレコードと持たないレコードを混ぜて保存すると、`RecordId` だけを持つレコードが新規作成される

- [x] **対象ファイル**: [`src/KintoneNetLibrary/Application/UseCases/Services/KintoneTypedCrudService.cs:594`](src/KintoneNetLibrary/Application/UseCases/Services/KintoneTypedCrudService.cs#L594)
- **問題**: `SplitRecordsAsync` は、更新キーを持つレコードが 1 件でもあると、「更新キーが既存レコードに一致したもの」だけを更新対象にし、それ以外はすべて作成対象にする。そのため、更新キーが空で `RecordId` を持つレコード（本来は更新対象）が新規作成され、レコードが重複する（12-4 の対応中に判明）。
- **対応方針**: 更新キーが空で `RecordId` を持つレコードは、更新キーを持たない場合と同様に更新対象にする。
- **実装内容**:
  - `SplitRecordsAsync` で、更新キーを持たず `RecordId` を持つレコードを更新対象にした。更新キーを持つレコードは従来どおり、更新キーが既存レコードに一致しなければ作成対象になる（`RecordId` を併せ持っていても更新キーを優先する）。
  - テスト: [`KintoneTypedCrudServiceSplitFetchTests.cs`](tests/KintoneNetLibrary.Tests/Services/KintoneTypedCrudServiceSplitFetchTests.cs) の `SaveAsyncWhenMixedRecordWithOnlyRecordIdIsUpdated` を追加。単体テスト全 402 件成功を確認。

---

## 13. `StreamCursorStreamAsync` が HTTP のストリームを巻き戻している問題（2026-12-24）

PR #6（カーソル削除の `GAIA_CN01` 対応）のレビュー中に判明した。

### 13-1. 巻き戻せないストリームに `Position = 0` を設定している

- [x] **Issue**: [#7](https://github.com/k14a/KintoneNetLibrary/issues/7)
- **対象ファイル**: [`src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.RawFind.cs:619`](src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.RawFind.cs#L619), [`src/KintoneNetLibrary/Application/Interfaces/IKintoneCursorApi.cs:47`](src/KintoneNetLibrary/Application/Interfaces/IKintoneCursorApi.cs#L47)
- **問題**: `StreamCursorStreamAsync` は、`FetchCursorStreamAsync`（`HttpCompletionOption.ResponseHeadersRead`）で得たレスポンスのストリームを `JsonDocument.ParseAsync` で読み切った後、`stream.Position = 0` で巻き戻してから呼び出し側に返している。実際の HTTP 通信ではこのストリームは巻き戻せない（`CanSeek` が false）ため、`NotSupportedException` になるはず（実環境では未確認）。
  - 単体テストでは、モックの `StringContent` が巻き戻せるストリームを返すため、この問題が表に出ない（[`KintoneApiCursorDeleteTests.cs`](tests/KintoneNetLibrary.Tests/Api/KintoneApiCursorDeleteTests.cs) の `StreamCursorStreamAsyncWhenDeleteReturnsGaiaCn01CompletesWithSingleWarning` は通る）。
  - リポジトリ内に呼び出し元はないが、`IKintoneCursorApi` の公開メソッドである。
  - `JsonDocument` を `using var` で保持したまま `yield return` しており、ページを処理している間も各ページの `JsonDocument` を保持し続ける。
- **対応方針**: `StreamCursorAsync`（[`KintoneApi.Cursor.cs`](src/KintoneNetLibrary/Infrastructure/Api/KintoneApi.Cursor.cs)）と同様に、`MemoryStream` にコピーしてから `next` を判定し、巻き戻して返す。`StreamCursorAsync` とほぼ同じ処理になるため、どちらかに寄せるか、10-3「public API の整理」で廃止を検討する。
  - テストでは、巻き戻せないストリームを返すハンドラーを使い、問題が再現することを確認してから修正する。
- **実装内容**:
  - `StreamCursorStreamAsync` は `StreamCursorAsync` を呼び出すだけにした（同じ処理のため寄せた。公開メソッドなので廃止はしていない）。
  - `StreamCursorAsync` の 1 ページ分の処理を `FetchCursorPageAsMemoryStreamAsync` に切り出した。レスポンスを `MemoryStream` にコピーした後、レスポンスのストリームを破棄し、`next` の判定に使う `JsonDocument` も `yield return` の前に破棄するようにした。
  - テスト: [`KintoneApiCursorStreamTests.cs`](tests/KintoneNetLibrary.Tests/Api/KintoneApiCursorStreamTests.cs) を追加（巻き戻せないストリームを返すスタブで 2 ページの取得と、途中で列挙をやめた場合のカーソル削除を確認）。修正前は `StreamCursorStreamAsync` の 2 件が `NotSupportedException` で失敗することを確認した。単体テスト全 411 件成功を確認。
  - `StreamCursorPagesAsync` も `JsonDocument` を保持したまま `yield return` しているが、巻き戻しの問題はないため今回は変更していない。
