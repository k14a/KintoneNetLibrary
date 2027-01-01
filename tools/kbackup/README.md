# kbackup

## 1. Overview（概要）

kbackup は、Kintone のレコードとフィールド情報をバックアップするための軽量 CLI ツールです。
バックアップ処理の本体は `KintoneNetLibrary.Backup` が担当しており、kbackup はその薄い CLI ラッパーとして動作します。

## 2. Requirements（動作環境）

- .NET 10
- Kintone API Token
- Windows / macOS / Linux で動作します

## 3. Installation（インストール）

1. リポジトリをクローンします。
   ```bash
   git clone https://github.com/k14a/KintoneNetLibrary.git
   cd KintoneNetLibrary/tools/kbackup
   ```
2. ビルドします。
   ```bash
   dotnet build src/KBackup.Cli/KBackup.Cli.csproj
   ```
3. 実行します。
   ```bash
   dotnet run --project src/KBackup.Cli/KBackup.Cli.csproj -- backup --app-id <APP_ID> --api-token <API_TOKEN>
   ```

`dotnet tool install` での配布には、まだ対応していません。

## 4. Usage（使用例）

### バックアップ

```bash
dotnet run --project src/KBackup.Cli/KBackup.Cli.csproj -- backup \
  --sub-domain example \
  --app-id 123 \
  --api-token YOUR_API_TOKEN
```

| オプション | 必須 | 説明 |
|---|---|---|
| `--sub-domain` | ✓ | Kintone サブドメイン（例: `example`） |
| `--app-id` | ✓ | アプリ ID |
| `--api-token` | | API トークン |
| `--out-dir` | | バックアップ先の親ディレクトリ（デフォルト: `.`） |
| `--split` | | ファイルあたりのレコード数（デフォルト: 500、最大: 500） |
| `--query` | | レコードを絞り込むクエリ式（`limit` と `offset` は指定できない） |
| `--download-files` | | 添付ファイルをダウンロードするか（デフォルト: `true`） |
| `--include-field-schema` | | フィールドスキーマを含めるか（デフォルト: `true`） |
| `--overwrite` | | 既存ファイルを上書きするか（デフォルト: `false`） |

### リストア

```bash
dotnet run --project src/KBackup.Cli/KBackup.Cli.csproj -- restore \
  --sub-domain example \
  --app-id 123 \
  --api-token YOUR_API_TOKEN \
  --backup-dir backup/AppId000123/20260101_123456
```

| オプション | 必須 | 説明 |
|---|---|---|
| `--sub-domain` | ✓ | Kintone サブドメイン |
| `--app-id` | ✓ | アプリ ID |
| `--api-token` | | API トークン |
| `--backup-dir` | ✓ | バックアップのルートディレクトリ |
| `--mode` | | 復元モード: `FullReplace` / `Upsert` / `Merge`（デフォルト: `Upsert`） |
| `--restore-files` | | 添付ファイルも復元するか（デフォルト: `true`）。`false` の場合、更新する既存レコードの添付ファイルは変更せず、新規レコードの添付ファイルは空にする |
| `--dry-run` | | 実際には変更を行わないドライラン |
| `--validate-only` | | バリデーションのみ実行 |
| `--force` | | スキーマ検証をスキップ（要注意） |

復元モードの違い:

| モード | 動作 |
|---|---|
| `FullReplace` | 既存レコードをすべて削除してからバックアップを挿入 |
| `Upsert` | レコード ID が一致すれば更新、なければ新規挿入（デフォルト） |
| `Merge` | レコード ID が一致すれば変更せず、なければ新規挿入 |

#### ルックアップフィールドがあるアプリのリストア

kintone REST API の仕様により、ルックアップの設定と参照先アプリのレコードによっては、リストアが失敗します。リストアの前に、次の点を確認してください。

- ルックアップの「コピー元のフィールド」が、参照先アプリの「レコード番号」か、「値の重複を禁止する」を設定したフィールドである（[kintone REST API の共通仕様](https://cybozu.dev/ja/kintone/docs/rest-api/overview/kintone-rest-api-overview/)）。どちらでもない場合は、参照先アプリで「値の重複を禁止する」を設定してください。自動計算を設定した「文字列（1行）」フィールドの場合は、値を登録できません
- ルックアップの値と一致するレコードが、参照先アプリにある。参照先アプリもリストアする場合は、参照先を先にリストアしてください
- `--api-token` に、リストア先と参照先の両方のアプリのトークンを、カンマ区切りで指定している（[複数の API トークンの指定](https://cybozu.dev/ja/kintone/docs/rest-api/overview/authentication/)）。参照先のトークンには、レコード閲覧の権限が必要です

ルックアップでコピーされるフィールドの値は、バックアップした時点の値ではなく、リストアした時点の参照先アプリの値になります。

「レコード番号」をコピー元にしている場合、参照先アプリを `FullReplace` でリストアするとレコード番号が変わるため、元のレコードを参照できなくなります。

「コピー元のフィールド」の設定と、参照先アプリの設定を `--api-token` のトークンで取得できるかは、レコードを変更する前に確認します。問題がある場合は、`FullReplace` でも既存のレコードを削除せずに中止します。`--validate-only` や `--dry-run` でも確認し、`--force` でも省略しません。

次の点は事前に確認しないため、注意してください。

- ルックアップの値と一致するレコードが、参照先アプリにあるか。`FullReplace` は既存のレコードをすべて削除してから登録するため、一致するレコードがないと、**既存のレコードを削除した後に失敗します**。同じアプリを参照するルックアップでは、参照先のレコードも削除されるため、特に注意してください
- `Upsert` で更新する既存のレコードのルックアップ。「コピー元のフィールド」の設定によっては、更新の途中で失敗することがあります

### 終了コード

`backup` と `restore` のどちらも、次の終了コードを返します。`--json` を指定した場合も同じです。

| 終了コード | 意味 |
|---|---|
| `0` | 成功 |
| `1` | 失敗（オプションや設定ファイルの誤りも含む） |
| `2` | 処理は最後まで終わったが、警告がある。一部の添付ファイルをダウンロードできなかった場合など |

シェルスクリプトなどで自動実行する場合は、`0` 以外のときにログを確認してください。

## 5. Output（生成されるファイル）

バックアップを実行すると、`--out-dir` の下にアプリと日時（UTC）ごとのディレクトリを作成します。リストアでは、この日時のディレクトリを `--backup-dir` に指定します。

```
AppId000123/
  20260101_123456/
    manifest.json          # バックアップの情報
    fields.json            # フィールド定義（リストアに必要）
    layout.json            # レイアウト
    data/
      part_00001.json      # レコード（--split の件数ごとに分割）
      part_00002.json
    files/
      1/Attachments/a.txt  # 添付ファイル（レコード Id / フィールドコード / ファイル名）
```

## 6. How It Works（内部構造の簡単な説明）

kbackup のバックアップ処理本体は `KintoneNetLibrary.Backup` に委譲されています。
kbackup は、CLI 入力の解釈と出力ファイルの生成を行う薄いラッパーです。

## 7. Relation to kmodel（kmodel との連携）

`fields.json` は [kmodel](../kmodel/README.md) のモデル生成に利用できます。
kmodel でのモデル定義や型生成の元データとして活用可能です。

## 8. License（MIT）

MIT License
