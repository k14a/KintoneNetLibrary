# KintoneNetLibrary.IntegrationTests

本ライブラリの利用者が、自身の Kintone 環境で本ライブラリが期待どおり動作するかを確認するための統合テストです。

- 実際の Kintone アプリに対してレコードの作成・更新・削除やファイルのアップロードを行います。**必ずテスト専用のアプリを指定してください。**
- 接続設定がない場合、実環境が必要なテストはスキップされます（`dotnet test` は失敗しません）。
- CI では実行していません。

## テスト用アプリの準備

[Models/BookModel.cs](Models/BookModel.cs) の `KintoneItem` 属性に記載されたフィールドコード・フィールドタイプを持つアプリを作成してください。
サブテーブル `Details` の列も同ファイルに定義されています。

API トークンには、レコードの閲覧・追加・編集・削除の権限を付与してください。

## 接続設定

次のどちらかの方法で設定します。両方ある場合は環境変数が優先されます。

### 環境変数

| 環境変数 | 内容 |
|---|---|
| `KINTONENETLIBRARY_TEST_DOMAIN` | ドメイン（例: `example.cybozu.com`） |
| `KINTONENETLIBRARY_TEST_API_TOKEN` | API トークン |
| `KINTONENETLIBRARY_TEST_APP_ID` | アプリ ID |

いずれか 1 つでも設定されている場合は環境変数による設定とみなし、不足があるとテストは失敗します。

### TestConfig.json

[TestConfig.json.sample](TestConfig.json.sample) を `TestConfig.json` という名前でコピーし、値を書き換えてください。
`TestConfig.json` は `.gitignore` 対象のため、コミットされません。

```json
{
  "Domain"    : "example.cybozu.com",
  "ApiToken"  : "YOUR_API_TOKEN",
  "AppId"     : 123
}
```

## 実行

```sh
dotnet test tests/KintoneNetLibrary.IntegrationTests
```
