# Changelog

本ドキュメントは、KintoneNetLibrary の変更履歴を管理するものである。  
各バージョンにおける追加機能、改善、修正内容を明確に記録し、利用者およびコントリビューターが変更点を把握しやすいように整理する。

本プロジェクトは [Semantic Versioning](https://semver.org/) に準拠する。

---

## [Unreleased]

### Added

- Kintone API の追加機能に対応する予定の項目
- 型変換辞書の拡張（予定）

---

## [1.1.0] – 2027-01-01

**KintoneNetLibrary.CodeGen** と **kmodel** の TypeScript と Go の出力、必須項目の検証などの機能を追加したバージョン。1.0.1 から更新しても、生成済みのファイルには影響しない。コードを生成し直す場合と、**kbackup** の終了コードを確認している場合は、「Changed」と「Fixed」を確認すること。

### Added

- **KintoneNetLibrary.CodeGen** と **kmodel** で、TypeScript の型定義（値だけを持つ `interface`）の出力に対応（#68）。README には対応言語として記載していたが、これまでは例外になっていた
- **KintoneNetLibrary.CodeGen** と **kmodel** で、Go の構造体（値だけを持つ `struct`）の出力に対応（#69）。パッケージ名は `GoEmitterOptions.PackageName`（kmodel は `go.packageName`）で指定する
- **KintoneNetLibrary.CodeGen** と **kmodel** の C# の出力で、kintone で必須に設定されているフィールドの属性に `IsRequired = true` を付けるように対応（#91）。テーブルの行のフィールドも対象。生成し直したモデルを `KintoneModelValidator.ValidateRequiredFields` や `TryValidateModelStructure` に渡している場合は、必須のフィールドが空のときにエラーになる。生成済みのファイルには影響しない
- 登録・更新の前に、必須項目（`IsRequired = true` のフィールド）が設定されているかを検証するオプション `KintoneExecutionOptions.ValidateRequiredFields` を追加（#92）。既定は `false` で、これまでと動作は変わらない。未設定の項目がある場合は、1 件も送信せずに、該当するレコードと項目をまとめた `InvalidOperationException` にする

### Changed

- **KintoneNetLibrary.CodeGen** と **kmodel** の出力で、ファイルの先頭のコメントから、直接編集しないように求める文を削除（#81）。生成したコードは、利用者が編集する前提のため。Go では `DO NOT EDIT.` の書式をやめたため、生成したファイルも静的解析などのツールの対象になる
- **kmodel** の設定 `generateEnums` を廃止（#75）。選択肢は enum にせず、ドロップダウンとラジオボタンは文字列、チェックボックスと複数選択は文字列のコレクションで出力する。これまでも出力には影響していなかったため、設定に残っていてもエラーにはならず、出力も変わらない
- **KintoneNetLibrary.CodeGen** の `CodeEmitterOptions.GenerateEnums` を非推奨に変更（#75）。次のメジャーバージョンで削除する
- **KintoneNetLibrary.CodeGen** と **kmodel** の C# と Python の出力で、フィールドコードを英数字の名前に変換できない場合に、該当する行でエラーになるように変更（#72）。これまではビルドや実行がエラーにならず、修正が必要な箇所に気付けなかった。C# は `#error`、Python は `[TODO_顧客番号]: str` の形で出力する。C# では、`SubTable_受注明細` のように補っていたサブテーブルのプロパティ名も対象になる。生成し直してエラーになった場合は、名前を修正するか、名前テーブルで指定すること。生成済みのファイルには影響しない
- **KintoneNetLibrary.CodeGen** と **kmodel** の Python の出力で、クラス名の指定（`MainClassName`、kmodel は `className`）をクラス名に反映し、テーブルをメインのクラスのフィールドに含めるように変更（#74）。生成し直すと、クラス名と、インスタンスの作成時に渡す引数が変わる場合がある。生成済みのファイルには影響しない
- **KintoneNetLibrary.CodeGen** と **kmodel** の C# の出力で、漢字などのフィールドコードを持つテーブルの行のクラス名を、`SubTable受注明細` のように日本語のまま出力するように変更（#79）。これまでは `SubTable_`、`SubTable_1` となり、どのテーブルのものか分からなかった。生成し直すとクラス名とファイル名が変わる。生成済みのファイルには影響しない

### Fixed

- **KintoneNetLibrary.CodeGen** と **kmodel** の Python の出力で、`UseTypeHint` が `false` のとき、チェックボックスと複数選択が `str` になる問題を修正（#75）。`list[str]` で出力する
- **KintoneNetLibrary.CodeGen** と **kmodel** の Python の出力で、数字で始まるフィールドコードが構文エラーになる問題を修正（#74）。`_2nd_name` のように `_` を付ける
- **KintoneNetLibrary.CodeGen** と **kmodel** の Python の出力で、漢字のフィールドコードを持つテーブルが複数あると行のクラス名が重複し、エラーなしで上書きされる問題を修正（#74）。フィールド名が重複する場合は、2つ目以降を該当する行のエラーにする
- **kbackup** で、バックアップやリストアに失敗しても終了コードが 0 になる問題を修正（#89）。失敗した場合は 1 を返す。一部の添付ファイルをダウンロードできなかった場合など、警告がある場合は 2 を返す。終了コードを確認しているスクリプトでは、これまで気付けなかった失敗で止まるようになる

---

## [1.0.1] – 2027-01-01

1.0.0 の不具合を修正したバージョン。**KintoneNetLibrary.Backup** で空の添付ファイルを含むバックアップをリストアすると、データが失われる場合がある問題の修正を含む。

### Changed

- カーソルで取得するメソッド（`StreamCursorPagesAsync` / `StreamRecordsAsync` / 文字列のクエリを渡す `CreateCursorAsync`）と、バックアップのクエリに `limit` / `offset` を指定した場合に、リクエストを送る前に理由の分かる例外にするように変更（#82）。kintone のカーソルでは指定できない
- `UploadFileAsync` で、空（0 バイト）のファイルもアップロードするように変更（#84）。これまでは `InvalidOperationException` になっていた
- **KintoneNetLibrary.Backup** と **kbackup** のリストアで、ルックアップの「コピー元のフィールド」が「レコード番号」でも「値の重複を禁止する」を設定したフィールドでもない場合に、レコードを変更する前に中止するように変更。kintone の仕様で値を登録できず、`FullReplace` では全レコードを削除した後に失敗していたため。参照先アプリのフィールド設定も取得するため、API トークンには参照先アプリのトークンも必要（ルックアップの値の登録にも必要なもの）

### Fixed

- `limit` を付けたクエリ（`KintoneQuery.Limit` を含む）で、条件に合うレコードが 101 件以上あるとエラーになる問題を修正（#82）。`limit` がある場合は、件数の確認とカーソルを使わずに取得する
- `RawFindByQueryAsync` / `RawFindByQueryAsStreamAsync` に `offset` だけを付けたクエリを渡すと、残りのレコードが 100 件以下でも、条件に合うレコードが 101 件以上あるとエラーになる問題を修正（#82）。残りが 100 件を超える場合は、`limit` も指定するように伝える例外にする
- 検索する値に `limit 10` や `offset` などの文字列が含まれる場合に、`limit` / `offset` の指定と誤って判定する問題を修正（#82）
- **KintoneNetLibrary.Backup** と **kbackup** で、バックアップに空（0 バイト）の添付ファイルがあるとリストアが失敗し、`FullReplace` では全レコードを削除した後に止まる問題を修正（#84）

---

## [1.0.0] – 2026-12-27

nuget.org で公開する最初のバージョン。0.9.1 から更新する場合は、「Changed」の **破壊的変更** を確認すること。

### Added

- コマンドラインツールの **kbackup** と **kmodel** を、別のリポジトリから `tools/` に移動。ライブラリの NuGet パッケージには含まれない。以降の変更は本ファイルに記録する
- NuGet パッケージ（`KintoneNetLibrary` / `KintoneNetLibrary.CodeGen` / `KintoneNetLibrary.Backup`）の情報、README、シンボルパッケージと、公開用のワークフローを追加（#2）
- **KintoneNetLibrary.CodeGen** と **KintoneNetLibrary.Backup** で、XML ドキュメントのファイルを出力するように対応
- **KintoneNetLibrary.IntegrationTests** の接続設定を環境変数（`KINTONENETLIBRARY_TEST_DOMAIN` / `KINTONENETLIBRARY_TEST_API_TOKEN` / `KINTONENETLIBRARY_TEST_APP_ID`）からも読み込めるように対応
- **KintoneNetLibrary.IntegrationTests** に、`KintoneQuery` の検索、`KintoneTypedCrudService` の保存・削除、バックアップとリストアのテストと、テスト用アプリにフィールドを追加するツール（`TestApp/SetupTestApp.cs`）を追加
- パスワード認証（`UserPasswordAccess`、`KintoneAccessFactory.CreateBasicAuthAccess`）に対応（#22）。これまでは例外になっていた
- レコード取得（`records.json`）で URL が `KintoneConstants.KintoneGetRequestUrlMaxLength`（7000 文字）を超える場合は、POST に `X-HTTP-Method-Override: GET` を付け、パラメーターをリクエストボディで送信するように対応（URL 長上限 8KB による「Request URL Too Large」や切断を回避）
- クエリの文字列値を引用符で囲みエスケープする `KintoneQueryValue.Quote` を追加
- `KintoneItemAttribute.ResolveFieldCode` を追加（`FieldCode` が未指定の場合はプロパティ名を返す）
- モデルに `SendRevision` を追加（#20）。`true` にすると更新時にリビジョン番号を送信し、読み込み後に他の人が更新したレコードを競合エラーとして検出できる。既定は `false` で、これまでどおり送信しない
- `KintoneQuery` の `In` / `NotIn` を、複数選択・チェックボックス（文字列のリスト）、ユーザー・組織・グループ（コードで比較）、`KintoneDateTime` / `KintoneDateOnly` / `KintoneTimeOnly` / `DateOnly` / `TimeOnly` に対応（#29）
- `KintoneQuery` の `Where` で、`x.MultiSelector.Contains("a")` の書き方に対応（#29）。`MultiSelector in ("a")` を出力する
- `SECURITY.md`（脆弱性の報告方法）を追加

### Changed

- **破壊的変更**: `CreateAsync` / `UpdateAsync` / `SaveAsync` / `SaveWithRetryAsync` で、これまで呼び出されていなかった `OnBeforeCreateAsync` / `OnAfterCreateAsync` / `OnBeforeUpdateAsync` / `OnAfterUpdateAsync` / `ValidateBeforeSave` を呼び出すように変更（#21）。オーバーライドしている場合は処理が動き始めるため、内容を確認すること。送信前のフックはレコードごとに 1 回（単件の再試行では呼び直さない）、書き込み後のフックは成功したレコードだけに呼び出す。作成の失敗後に更新として再試行する場合は、更新のフックも呼び出す
- `FindAsync` / `FindByIdsAsync` に空の Id リストだけを渡した場合、全件取得ではなく空の結果を返すように変更（null の場合は従来どおり全件取得）
- `DeleteAsync` で `RecordId` が未設定のモデルを、存在確認の有無にかかわらず `Failed` に入れるように変更（これまで `validateExistence: false` では結果に含まれず、該当するモデルだけを渡すと例外になっていた）
- `FindAsync` で kintone のエラーを包み直さず、`Error` を持つ `KintoneException` をそのまま送出するように変更（#19）。これまで `InnerException` からエラーを取り出していた場合は、例外の `Error` を直接参照すること
- `KintoneNetLibrary` のアセンブリバージョンを、固定の値ではなく `<Version>` から決めるように変更（#27）。バージョンは `src/Directory.Build.props` で一括管理する。1.0.0 では `1.0.0.0` で、0.9.1 と同じ値になる。破壊的変更があるため、DLL を直接差し替えている場合は、利用側の再ビルドが必要
- 例外文・`ErrorMessage`・ログの文章を日本語に統一（#28）。例外の型、エラーコード、ログのレベルと EventId は変わらない。文章で判定している場合は、例外の型や `KintoneException.Error` の `Code` を使うこと
- `DeleteAsync` に存在しないレコードを 1 件だけ渡した場合も、例外ではなく `Failed` に入れるように変更（複数件の場合と同じ動作）
- **破壊的変更**: `KintoneDateTime` の日時を UTC に変換して送信するように変更。`DateTimeKind.Unspecified` の値は実行環境の現地時刻として扱う。これまで利用側で時差を補正していた場合は、補正処理を削除すること。UTC の時刻を渡す場合は `DateTimeKind.Utc` を指定すること
- **破壊的変更**: `KintoneQuery`（`Where` / `In` / `Equal` / `WhereEquals` / `WhereIdsEquals` など）、`RawFindByFieldAsync`、`RawFindByIdsAsync` で、文字列の値に含まれる `"` と `\` を `\` でエスケープするように変更。これまで利用側でエスケープしてから値を渡していた場合は、二重にエスケープされるため、利用側のエスケープ処理を削除すること
- `SaveAsync` / `SaveWithRetryAsync` の保存前の既存レコード取得を、更新キーの値 100 件以下かつ URL エンコード後 4000 文字以下（`KintoneConstants.KintoneFindQueryMaxLength`）ごとに分割し、取得するフィールドを `$id` / `$revision` / 更新キーに絞るように変更
- `FindByIdsAsync` / `RawFindByIdsAsync` / `RawFindByIdsAsStreamAsync` で 101 件以上を取得する場合、100 件ずつ GET で取得して結合するように変更（`FindByIdsAsync` はカーソル API を使わなくなり、`fieldCodes` が反映されるようになった）
- フィールドを指定した Id 指定の取得でも、`$id` / `$revision` を必ず取得するように変更
- `SaveAsync` / `SaveWithRetryAsync` で、kintone 側で更新キーの値が重複していて既存レコードが複数見つかった場合、例外で保存全体を失敗させず、該当するレコードだけを `Failed` に入れるように変更
- 件数取得のリクエストで、`records.json` に存在しない `limit` パラメーターを送らず、クエリに `limit 1` を付けるように変更（クエリに `limit` / `offset` が含まれる場合はそのまま）
- **KintoneNetLibrary.IntegrationTests** を利用者が自身の環境で動作確認するための補助的なテストと位置づけ、接続設定がない場合は実環境が必要なテストをスキップするように変更
- **破壊的変更**: CodeGen で、数値フィールドを `int?` ではなく `decimal?`（Python は `Decimal | None`）で出力するように変更。kintone の数値フィールドには整数と小数の区別がなく、`int?` では小数の値が null になっていた。モデルを生成し直すと、`int` として使っている箇所の修正が必要になる場合がある。生成済みのモデルはそのまま使える
- **KintoneNetLibrary.IntegrationTests** から SixLabors.ImageSharp / ImageSharp.Drawing / Fonts への依存を削除し、テスト用 PNG ファイルを標準ライブラリのみで生成するように変更（ImageSharp 3.1.11 の既知の脆弱性への対応。修正版はビルド時にライセンスキーを要求するため更新ではなく削除とした）
- フィールドを指定せずに 101 件以上を取得する場合、モデルの属性にあるフィールドだけでなく、100 件以下の場合と同じく全フィールドを取得するように変更（#20）。応答のサイズを抑えたい場合は `fieldCodes` を指定すること
- **破壊的変更**: `KintoneQuery` の `In` / `NotIn` / `Between` / `NotBetween` で、`DateTime` を UTC に変換して出力するように変更（#29）。これまでは現地時刻に `Z` を付けて出力していたため、時差の分だけずれた条件になっていた。`DateTimeKind.Unspecified` の値は `TimeZone`（既定は実行環境）の時刻として扱う。これまで利用側で時差を補正していた場合は、補正処理を削除すること
- `KintoneQuery` の `Where` で、空のリストの `Contains` を `ArgumentException` にするように変更（#29）。これまでは `Field in ()` という不正なクエリを出力していた
- **破壊的変更**: 使われていない公開型と、ライブラリの内部だけで使う公開型を、公開 API から外すように変更（#28）
  - 削除: `KintoneRecord`、`KintoneField`、`KintoneRecords`、`KintoneRecordResponse`、`KintoneRecordsResponse`、`KintoneResponseWrapper`、`KintoneResponseListWrapper`、`KintoneApi.CursorFetch`、`KintoneContentConverter`、`KintoneRecordConverter`、`KintoneRecordConverterFactory`、`KintoneAppMetadataFactory`、`KintoneQueryOperators`、`KintoneDiffTypes`、`KintoneTypeExtension`、`KintoneFieldCodeHelper`、`ILoggerExtensions`、`PostedFile`、`MimeTypeWrapper`
  - `internal` に変更: `KintoneQueryExpression`、`KintoneExpressionVisitor`、`KintoneSpecialFieldExpression`、`KintoneQueryValidator`、`KintoneErrorConverter`、`KintoneJsonOptions`、`JsonOptionsUtil`、`TimeOnlyJsonConverter`、`IListExtensions`
  - JSON の設定を使っていた場合は `DefaultJsonOptions.Default`、日付の文字列変換を使っていた場合は `DateTime.ToString` の書式指定に置き換えること

### Fixed

- **kbackup** がバックアップとリストアの開始時に例外で止まる不具合を修正
- **kbackup** を設定ファイルなしで使うと、`--download-files` / `--include-field-schema` / `--restore-files` / `--escape` の既定値（`true`）が効かず、添付ファイルとフィールド定義が保存されない不具合を修正。フィールド定義（`fields.json`）のないバックアップはリストアできないため、該当する場合は取り直すこと
- **KintoneNetLibrary.Backup** の `BackupOptions.SplitSize` と **kbackup** の `--split` の既定値が 1000 で、kintone のカーソルの上限（500 件）を超えていた不具合を修正。既定値を 500 にし、**kbackup** では 501 以上を指定するとエラーにする
- **kbackup** の設定ファイルで `OutputDirectory` を省略すると、例外になる不具合を修正（カレントディレクトリに保存する）
- **kmodel** の `diff` が、`raw` で保存したメタデータを読み込めず例外になる不具合を修正
- `KintoneQuery` の `In` / `NotIn` と `Where` の `Contains` で、kintone が `in` に対応していない日付・時刻・日時のフィールドにも `in` を出力していた不具合を修正（#29）。`=` と `or`（否定は `!=` と `and`）で出力する
- `KintoneQuery` の `Between` / `NotBetween` で、日付フィールドに日時の形式を出力していた不具合を修正（#29）
- `KintoneQuery` の `Where` で、リストの中の null を `null` と出力していた不具合を修正（#29）。空の値（`""`）として出力する
- `KintoneQuery` の `Where` で、比較値に使ったメソッド呼び出し（`int.Parse(...)` など）と変数のメンバー（`item.User.Code` など）が、不正なクエリや例外になっていた不具合を修正（#29）
- `KintoneQuery` の `Where` で、フィールドに対する未対応のメソッド呼び出し（`x.Title.StartsWith(...)` など）が不正なクエリを出力していた不具合を修正（#29）。`NotSupportedException` にする
- `Access` の `guestSpaceId` を指定しても、通常のスペースの URL に送信していた不具合を修正（#22）。`ShowUrl` もゲストスペースの URL を返す
- `Access` の `basicAuthUser` / `basicAuthPassword` を指定しても、`Authorization` ヘッダーを送信していなかった不具合を修正（#22）
- `RecordId` が未設定のモデルだけを `DeleteAsync` に渡すと、アプリの全レコードが削除対象になっていた不具合を修正（#12）
- 日時フィールドを読み込んでそのまま更新すると、実行環境の時差の分だけ日時がずれていた不具合を修正（#13）
- 日付フィールドを `KintoneDateTime` で定義した場合に、日時の形式で送信していた不具合を修正（日付だけを送信する）
- サブテーブルの行 Id が読み込み時に失われ、更新時に空文字列で送信されていた不具合を修正（#14）。新しい行と新規作成では行 Id を送信しない
- `KintoneQuery` で OR を含む条件を AND と組み合わせた場合に、括弧が付かず条件の意味が変わっていた不具合を修正（#15）
- `KintoneQuery` でフィールドを式で指定した場合（`Where` / `In` / `IsNull` / `OrderBy` など）と `FieldRef` で、`FieldCode` ではなくプロパティ名を出力していた不具合を修正（#16）
- `KintoneQuery` の `Where` で、否定（`!`）が無視され、逆の条件になっていた不具合を修正（#29）。`!list.Contains(x.Field)` は `not in`、比較の否定は逆の演算子で出力し、変換できない否定は `NotSupportedException` にする
- `KintoneQuery` の `Where` で、変数に付けた単項演算子（`-value` など）が無視されていた不具合を修正
- `KintoneQuery` の `Ascending(string)` / `Descending(string)` で指定した並び順が、クエリに出力されていなかった不具合を修正（#23）。フィールドが空の場合は `ArgumentException` にする
- `KintoneQuery` の `Where` で、配列の `Contains` が C# 14 以降で正しいクエリにならない不具合を修正
- ファイルのアップロードとダウンロードが相対 URL を使っていたため、README の DI 登録（`BaseAddress` を設定しない `HttpClient`）では例外になる不具合を修正（#17）。他の API と同じく、`Access` の `Domain` から組み立てた URL を使う
- `RawFindByIdsAsync` / `RawFindByIdsAsStreamAsync` で、レコード Id のフィールド `$id` ではなく `id` を条件に指定していた不具合を修正（#28）。`FindByIdsAsync` と同じクエリを送信する
- `RawFindXxx` でフィールドを指定して 101 件以上を取得した場合に、100 件以下の場合と違って `$id` / `$revision` が含まれなかった不具合を修正（#28）
- `KintoneQuery` の式で比較値の評価に失敗した場合に、原因をコンソールに出力していた不具合を修正（#28）。`NotSupportedException` の `InnerException` で確認できる
- アップロードのサイズ超過の例外文で、上限をバイト単位のまま「MB」と表示していた不具合を修正（#28）
- `JsonOptionsUtil.Clone` で、コンバーターなど一部の設定が引き継がれなかった不具合を修正（#28）
- `KintoneModelFileService` のダウンロードで、`FileKey` ではなくファイル名をキーとして渡していた不具合を修正（#18）
- `KintoneApi.DownloadFileAsync(fileKey, destination)` で既存のファイルより小さいファイルを保存すると、以前の内容が末尾に残る不具合を修正
- 添付ファイルのダウンロードで、Word・CSV・GIF・JSON などの形式が例外になっていた不具合を修正。ステータスコードが成功であれば、`Content-Type` にかかわらず内容を返す（ストリームでの取得も同様）。これに伴い `MimeTypeWrapper` を削除した
- `FindAsync` で、文字列の `query` または 1 件の Id と一緒に指定した `fieldCodes` が無視されていた不具合を修正（#19）
- 日付フィールドを `KintoneDateTime` で定義すると、値があるレコードの読み込みで例外になっていた不具合を修正（#24）
- **KintoneNetLibrary.Backup** の `RestoreMode.Merge` で、通常のバックアップから 1 件も復元されなかった不具合を修正（#25）。リストア先に存在しないレコードだけを作成する
- **KintoneNetLibrary.Backup** の `RestoreMode.Upsert` で、リストア先に存在しないレコードも更新しようとしていた不具合を修正（#25）。存在しない場合は作成する
- **KintoneNetLibrary.Backup** の `RestoreOptions.ValidateOnly` を `true` にしても、検証だけで終わらずにリストアを実行していた不具合を修正。既定の `FullReplace` では、リストア先の全レコードを削除していた
- `TestConfig.json.sample` のキー `AppID` を `AppId` に修正（`Id` への命名統一後、サンプルのままでは読み込みに失敗していた）
- `SaveAsync` / `SaveWithRetryAsync` で大量のレコードを保存すると、更新キーの値をすべて 1 回の GET の URL に載せていたため、kintone に接続を切断される不具合を修正
- `DeleteAsync` の存在確認で、kintone のフィールドコードではない `RecordId` を取得フィールドに指定していたため、存在するレコードを「見つからない」と判定するおそれがあった不具合を修正
- `FieldCode` を省略したプロパティが、レコードの読み込みで値が設定されず、書き込みでは空のフィールドコードで送信されていた不具合を修正（プロパティ名をフィールドコードとして扱う）
- README の対応ランタイムとサンプルコードを、現在の実装に合わせて修正（#27）。対応ランタイムは .NET 10 以降とする
- 更新キーを持つレコードと持たないレコードを混ぜて `SaveAsync` / `SaveWithRetryAsync` で保存すると、更新キーを持たず `RecordId` を持つレコードが新規作成されていた不具合を修正（`RecordId` で更新する）
- `RawFindAllAsync` / `RawFindByQueryAsync` / `RawFindByFieldAsync` と、それぞれの `AsStreamAsync` で 101 件以上のレコードを取得すると、応答の大きさや届き方によって例外になっていた不具合を修正。取得の途中で失敗した場合に、カーソルが削除されずに残る不具合も修正
- `KintoneQuery` の式で `RecordId`（と別名の `Id`）を指定すると、`$id` ではなく `RecordId` を出力していた不具合を修正。オーバーライドしてフィールドコードを指定した場合は、その指定を使う
- `KintoneQuery` の `Where` で、日付・時刻のフィールドを `DateTime` と比較すると、日時の形式で出力していた不具合を修正。フィールドの種類（`KintoneFieldType.Date` / `Time`）に合わせた形式で出力する
- 添付ファイルの保存（`KintoneModelFileService` と **KintoneNetLibrary.Backup**）で、ファイル名の検査を追加。ファイル名に使えない文字は `_` に置き換える
- **KintoneNetLibrary.Backup** で、1 つのフィールドに同名の添付ファイルが複数ある場合に、最初の 1 つしか保存していなかった不具合を修正。2 つ目以降は `名前_2.拡張子` のように番号を付けて保存し、リストアでは元の名前に戻す。以前のバックアップもリストアできるが、保存されていなかったファイルは 1 つ目の内容になるため、`RestoreResult.Warnings` で知らせる
- **KintoneNetLibrary.Backup** で、テーブル内の添付ファイルをバックアップもリストアもしていなかった不具合を修正。以前のバックアップにはテーブル内の添付ファイルがないため、レコードを新規作成する場合はその添付ファイルを除いて登録し、`RestoreResult.Warnings` で知らせる。必要な場合は、バックアップを取り直すこと
- **KintoneNetLibrary.Backup** のリストアで、添付ファイルがバックアップに欠けていると、レコードを削除・登録した後に止まっていた不具合を修正。レコードを変更する前に確認し、欠けている場合は何も変更せずに失敗する。`ValidateOnly` と `DryRun` でも確認する
- **KintoneNetLibrary.Backup** の `RestoreMode.Upsert` で `RestoreFiles` を `false` にすると、更新する既存レコードの添付ファイルが消えていた不具合を修正。テーブルの内外とも、リストア先の添付ファイルを変更しない。あわせて、更新ではテーブルの行 Id を送信し、行を作り直さないように変更
- **KintoneNetLibrary.Backup** の `RestoreResult.UploadedFiles` が常に 0 になっていた不具合を修正。アップロードした添付ファイルの数を返す
- 全件読み切ったカーソル（kintone 側で自動削除される）の削除が `GAIA_CN01` で失敗した場合に、正常系でも ERROR ログを出していた不具合を修正（WARN で記録する。例外の送出は従来どおり）。あわせて、`StreamCursorStreamAsync` で全件を読み終えた後に例外が出ていた不具合を修正
- `StreamCursorStreamAsync` が HTTP のレスポンスのストリームを巻き戻していたため、実際の通信では `NotSupportedException` になっていた不具合を修正（`StreamCursorAsync` と同じ処理にした）
- CodeGen の C# 出力で、必要な `using` がない、サブテーブルの行クラス名がメインモデルと一致しないなどの理由で、生成したモデルをコンパイルできなかった不具合を修正（#26）。`UseRecord` は `record` を出力し、`KintoneModelBase` を継承する場合は `class` にする
- CodeGen の C# 出力で、組織選択・グループ選択が `List<string>` になり、レコードを読み込めなかった不具合を修正（#26）。`List<KintoneOrganization>` / `List<KintoneGroup>` を出力する
- 組織選択・グループ選択を `List<KintoneOrganization>` / `List<KintoneGroup>` で定義すると、レコードの読み込みで例外になっていた不具合を修正（#26）。`KintoneModelValidator` もこれらの型と、サブテーブルの行の `List<T>` を受け付ける
- CodeGen の Python 出力で、選択肢のコメント（`# Options:`）の並び順が実行環境のカルチャによって変わる不具合を修正（文字コード順に固定）
- CodeGen の Python 出力で、クラス名が `10` のように数字で始まり、生成したコードが構文エラーになっていた不具合を修正。`App10` のように出力する
- CodeGen の Python 出力で、日付・時刻・日時のフィールドがサブテーブルだけにある場合に、`import datetime` を出力していなかった不具合を修正
- `decimal` / `decimal?` の数値フィールドの読み込みで、小数の区切りが「,」のカルチャでは値が変わっていた不具合を修正（`1.5` が `15` になる）
- モデルを継承しただけでは `Revision` / `CreatedTime` / `UpdatedTime` / `CreatedBy` / `UpdatedBy` / `Status` / `Assignee` に値が読み込まれなかった不具合を修正（#20）。フィールドコードを変更している場合も読み込む。`Assignee` には先頭の作業者が入る
- `KintoneUser` / `KintoneGroup` / `KintoneOrganization` の単一の値を読み込むと、`Code` と `Name` が空になっていた不具合を修正

---

## [0.9.1] – 2026-06-07

### Added

- **KintoneNetLibrary.Backup** プロジェクトを追加（バックアップ・リストア機能）
- **KintoneNetLibrary.IntegrationTests** プロジェクトを追加（実環境依存テストを分離）
- コンソールサンプルプロジェクトを追加（`samples/ConsoleSample/`）
- README をリファクタリング後の API に合わせて更新

### Changed

- **[破壊的変更] `KintoneModelBase` の CRUD メソッドに `IKintoneModelCrudService` を明示的に渡す形式に変更**（Service Locator パターンを廃止）
- **[破壊的変更] `IKintoneApi` を ISP に従い 4 サブインターフェースに分割**（`IKintoneRecordReadApi` / `IKintoneRecordWriteApi` / `IKintoneFileApi` / `IKintoneCursorApi`）
- **[破壊的変更] 識別子の命名規則を統一**（`ID` → `Id`、`AppID` → `AppId`、`RecordID` → `RecordId`、`FindByIDAsync` → `FindByIdAsync` 等）
- Clean Architecture の依存方向違反を修正（`IKintoneApiFactory` 戻り値を `IKintoneApi` に変更、`IKintoneRepository` のクエリ引数を整理）
- `NameConvertor` を `NameConverter` にリネーム（スペルミス修正）
- ロガー呼び出しを `LoggerMessage.Define` パターンに移行（CA1848/CA1873/CA2254 対応）
- ビルド警告を全件解消（CS8600 系 null 安全性、CS1570 系 XML コメント、CA 系アナライザー警告）
- 各ライブラリに `<Version>0.9.1</Version>` を設定

### Fixed

- `KintoneModelBase` の `ParseRecord<T>` が JSON フォーマット不一致で失敗していた問題を修正
- `ValidateSubTableRowStructure` で `[KintoneItem]` 属性なしのプロパティを誤ってエラー扱いしていた問題を修正
- `KintoneExpressionVisitor` の `Any` ハンドラが .NET 10 の `MemoryExtensions.Contains` 最適化に対応していなかった問題を修正

---

## [0.9.0] – 2026-05-01

### Added

- **KintoneModelBase** によるモデル駆動の利用スタイルを実装
- **KintoneTypedCrudService\<T\>** / **KintoneModelCrudService** による CRUD 操作のサービス層を追加
- **KintoneApi** による低レベル API アクセスを提供
- **cursor 自動運用機能**を実装し、大量データ取得を簡潔に実現
- **複数アプリを 1 プログラムで扱える設計**を導入
- 添付ファイルアップロード／ダウンロード API を実装
- バルク API（Bulk Request）に対応
- DI（依存性注入）に対応した構成を提供
- README、LICENSE、CONTRIBUTING.md を追加

### Changed

- なし（初期リリースのため）

### Fixed

- なし（初期リリースのため）

---

## [0.1.0] – 初期開発版（非公開）

- プロジェクト構成の作成
- 基本的な API 呼び出しの試作
- cursor 運用の検証
- モデル構造の検討
