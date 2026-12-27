# Contributing to KintoneNetLibrary

本ドキュメントでは、KintoneNetLibrary への貢献方法について説明します。本ライブラリは、.NET による Kintone 連携をより便利かつ拡張性の高いものとするため、コミュニティからの改善提案や Pull Request を歓迎します。

---

## 1. 貢献の前に

貢献を行う前に、以下をご確認ください。

- 本リポジトリの README を参照し、ライブラリの目的・設計思想を理解していること
- Issue や Pull Request の内容が、既存の議論と重複していないこと
- コーディング規約やプロジェクト構成に沿っていること

---

## 2. Issue の作成

脆弱性は Issue に書かず、[SECURITY.md](SECURITY.md) の方法で知らせてください。

バグ報告、改善提案、機能追加の要望などは Issue を作成してください。

Issue には以下の情報を含めると、議論がスムーズに進みます。

- 発生した問題または提案内容の概要
- 再現手順（バグの場合）
- 期待する動作
- 使用している .NET のバージョン
- 関連するログやコード断片（可能な範囲で）

---

## 3. Pull Request の作成

Pull Request（PR）は歓迎します。PR を作成する際は、以下の点にご留意ください。

### 3.1 ブランチ戦略

- `main` ブランチは安定版です。
- 新規機能や修正は `feature/xxxx` または `fix/xxxx` のようなブランチ名で作成してください。

### 3.2 PR に含めるべき内容

- 変更内容の概要
- 変更の背景（Issue 番号があれば記載）
- 動作確認方法
- 影響範囲（API 互換性、既存コードへの影響など）

### 3.3 コーディング規約

- C# の一般的なコーディング規約（Microsoft 推奨スタイル）に従ってください。
- 書式は `.editorconfig` に従ってください。CI で確認しているため、PR の前に `dotnet format whitespace KintoneNetLibrary.sln` を実行してください。
- 非同期メソッドは `Async` サフィックスを付けてください。
- 例外は必要な場合にのみ使用し、明確なメッセージを含めてください。
- 例外とログの文章は日本語で記述してください。
- JSON の変換には、既定の設定として `DefaultJsonOptions.Default` を使用してください。
- テストコードが必要な変更の場合は、単体テストを追加してください。

### 3.4 公開 API の変更

意図しない破壊的変更を防ぐため、公開 API の一覧を各プロジェクトの `PublicAPI.Shipped.txt` と `PublicAPI.Unshipped.txt` で管理しています。
公開メンバーを追加・変更・削除すると、ローカルのビルドでは警告（`RS0016` / `RS0017`）になり、CI では失敗します。意図した変更の場合は、一覧も更新してください。

- 追加: IDE のクイック修正、または次のコマンドで `PublicAPI.Unshipped.txt` に追記する

  ```bash
  dotnet format analyzers src/KintoneNetLibrary/KintoneNetLibrary.csproj --diagnostics RS0016 --severity warn
  ```

- 変更・削除: `PublicAPI.Unshipped.txt` に、`PublicAPI.Shipped.txt` の該当行の先頭に `*REMOVED*` を付けた行を追加する。破壊的変更になるため、`CHANGELOG.md` にも記載する

リリース時に、`PublicAPI.Unshipped.txt` の内容を `PublicAPI.Shipped.txt` に反映します。

### 3.5 リリース（メンテナー向け）

`KintoneNetLibrary`・`KintoneNetLibrary.CodeGen`・`KintoneNetLibrary.Backup` は、同じバージョンで同時に nuget.org に公開します。
公開した版は削除できない（非表示にできるだけ）ため、タグを push する前に内容を確認してください。

初回だけ、次の設定が必要です。

- nuget.org の Trusted Publishing に、リポジトリ `k14a/KintoneNetLibrary`、ワークフロー `publish.yml`、環境 `nuget` のポリシーを登録する
- GitHub のリポジトリに、環境 `nuget` と、変数 `NUGET_USER`（nuget.org の個人のユーザー名。Organization 名やメールアドレスではない）を設定する

リリースの手順は次のとおりです。

1. `src/Directory.Build.props` の `Version` を更新する
2. `CHANGELOG.md` の `[Unreleased]` の内容を、新しいバージョンの項目に移す
3. `PublicAPI.Unshipped.txt` の内容を `PublicAPI.Shipped.txt` に反映する
4. develop にマージした後、GitHub Actions の「Publish」を手動で実行し、作成されたパッケージ（`packages`）を確認する（手動の実行では公開されない）
5. develop を main にマージし、main のコミットに `v{Version}`（例: `v1.0.0`）のタグを付けて push する

タグを push すると、`.github/workflows/publish.yml` が nuget.org に公開し、GitHub Release を作ります。タグが main にない場合や、`Version`・`CHANGELOG.md` と一致しない場合は、公開する前に失敗します。

---

## 4. テスト

本ライブラリでは、品質維持のため単体テストを重視しています。

- 新規機能追加時は、可能な範囲でテストを追加してください。
- 既存機能の修正時は、関連テストの更新または追加を行ってください。
- テストは実環境（Kintone）に接続せずに実行できるよう、HTTP 通信をスタブ化した単体テストとして作成してください。
- CI では、単体テストを .NET 10 と .NET 11 の両方でビルドして実行します。ローカルでは .NET 10 だけで実行します。.NET 11 でも確認する場合は、.NET 11 の SDK と .NET 10 のランタイムを用意し、次のように実行してください。

  ```bash
  UnitTestTargetFrameworks="net10.0;net11.0" dotnet test KintoneNetLibrary.sln
  ```

`tests/KintoneNetLibrary.IntegrationTests` は、本ライブラリの利用者が自身の Kintone 環境で動作を確認するための補助的なテストです。
接続設定がない場合は自動的にスキップされるため、貢献にあたって実環境を用意する必要はありません。
設定方法は [tests/KintoneNetLibrary.IntegrationTests/README.md](tests/KintoneNetLibrary.IntegrationTests/README.md) を参照してください。

---

## 5. ドキュメント

README や `docs/` 以下のドキュメントに影響する変更を行った場合は、必要に応じてドキュメントも更新してください。

---

## 6. コミュニケーション

議論や質問は Issue または Pull Request 上で行ってください。  
建設的で丁寧なコミュニケーションを心がけていただけると助かります。

---

## 7. ライセンス

本プロジェクトへの貢献は、MIT License の下で提供されることに同意したものとみなします。

---

ご協力に感謝します。  
KintoneNetLibrary がより良いライブラリとなるよう、皆さまの貢献を歓迎します。
