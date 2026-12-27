# KintoneNetLibrary.IntegrationTests

本ライブラリの利用者が、自身の Kintone 環境で本ライブラリが期待どおり動作するかを確認するための統合テストです。

- 実際の Kintone アプリに対してレコードの作成・更新・削除やファイルのアップロードを行います。**必ずテスト専用のアプリを指定してください。業務で使用しているアプリは指定しないでください。**
- バックアップのテストには、**アプリの全レコードを削除する** `FullReplace` のリストアが含まれます。テストが作成したもの以外のレコードがある場合は、削除の前にテストを失敗させますが、指定するアプリの確認は必ず行ってください。
- 接続設定がない場合、実環境が必要なテストはスキップされます（`dotnet test` は失敗しません）。
- CI では実行していません。

## テスト用アプリの準備

1. kintone で「はじめから作成」を選び、テスト専用のアプリを新しく作成します。フィールドは次の手順で追加するため、配置する必要はありません。
2. アプリの設定の「API トークン」でトークンを生成し、**レコード閲覧・レコード追加・レコード編集・レコード削除・アプリ管理** を選んで保存します。
3. 「アプリを公開」を選びます（フィールドがないと公開できない場合は、「スペース」を 1 つ配置してください）。アプリ ID は、アプリの URL（`https://example.cybozu.com/k/123/` の `123`）で確認できます。
4. 次の「環境変数」のとおりに接続設定を行い、リポジトリのルートで次のコマンドを実行します。[TestApp/fields.json](TestApp/fields.json) のフィールドを追加し、アプリに反映します。

   ```sh
   dotnet run tests/KintoneNetLibrary.IntegrationTests/TestApp/SetupTestApp.cs
   ```

   変更の前にアプリ名を表示し、確認を求めます。レコードがあるアプリと、同じフィールドコードで種類の違うフィールドがあるアプリは変更しません。
   「アプリ管理」の権限はこの手順だけで使います。追加した後は外しても構いません。

このツールは接続設定を環境変数からだけ読み込みます。`TestConfig.json` には対応していません。

## 接続設定

次のどちらかの方法で設定します。両方ある場合は環境変数が優先されます。

### 環境変数

| 環境変数 | 内容 |
|---|---|
| `KINTONENETLIBRARY_TEST_DOMAIN` | ドメイン（例: `example.cybozu.com`） |
| `KINTONENETLIBRARY_TEST_API_TOKEN` | API トークン |
| `KINTONENETLIBRARY_TEST_APP_ID` | アプリ ID |

いずれか 1 つでも設定されている場合は環境変数による設定とみなし、不足があるとテストは失敗します。

macOS の標準のシェル（zsh）では、次のように入力すると、API トークンが画面にもコマンドの履歴にも残りません。設定は、そのターミナルを閉じると消えます。

```zsh
export KINTONENETLIBRARY_TEST_DOMAIN=example.cybozu.com
export KINTONENETLIBRARY_TEST_APP_ID=123
read -rs "KINTONENETLIBRARY_TEST_API_TOKEN?API トークン: " && export KINTONENETLIBRARY_TEST_API_TOKEN && echo
```

API トークンは、Issue・PR・コミット・チャットなどに貼り付けないでください。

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

「失敗」と「スキップ」がどちらも 0 件であれば、確認は完了です。スキップがある場合は、接続設定が読み込まれていません。

「テスト用アプリに必要なフィールドがありません」と表示された場合は、「テスト用アプリの準備」の手順 4 が完了していません。この場合、アプリにレコードは作成されません。

一部だけを実行する場合は、`--filter` を指定します。

| 確認する内容 | 指定 |
|---|---|
| 保存・更新・削除、リビジョンの競合 | `--filter FullyQualifiedName~KintoneTypedCrudServiceTests` |
| `KintoneQuery` の検索（`In`、日付・時刻・日時、レコード Id、エスケープ） | `--filter FullyQualifiedName~KintoneQueryTests` |
| バックアップとリストア（同名・テーブル内の添付ファイル、`FullReplace`、`RestoreFiles` が `true` / `false` の `Upsert`） | `--filter FullyQualifiedName~BackupRestoreTests` |

テストは作成したレコードを最後に削除します。途中で止めた場合などにレコードが残ると、`FullReplace` のテストは実行されずに失敗します。
その場合は、テスト専用のアプリであることを確認し、残ったレコードを kintone の画面で削除してから、もう一度実行してください。

### kbackup の確認（任意）

コマンドラインツールの **kbackup** も確認する場合は、kintone の画面で添付ファイルのあるレコードを 1 件登録し、次のコマンドを実行します。

```zsh
kbackup() { dotnet run --project tools/kbackup/src/KBackup.Cli/KBackup.Cli.csproj -- "$@" --sub-domain "$KINTONENETLIBRARY_TEST_DOMAIN" --app-id "$KINTONENETLIBRARY_TEST_APP_ID" --api-token "$KINTONENETLIBRARY_TEST_API_TOKEN"; }

mkdir -p ~/kintone-backup-test
kbackup backup --out-dir ~/kintone-backup-test

# 直前のバックアップの保存先
BACKUP_DIR=$(ls -d ~/kintone-backup-test/AppId*/* | tail -1)

# 変更せずに内容だけを確認する
kbackup restore --backup-dir "$BACKUP_DIR" --mode Upsert --dry-run

# 画面でレコードの内容を変更した後に実行すると、バックアップの内容に戻る
kbackup restore --backup-dir "$BACKUP_DIR" --mode Upsert
```

確認した後は、登録したレコードを削除してください。
