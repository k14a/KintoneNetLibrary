# KintoneNetLibrary

[kintone](https://kintone.cybozu.co.jp/) の REST API を扱う .NET クライアントです。

- 対象: .NET 10 以降
- モデルの定義による型付きの登録・取得・更新・削除
- 式で書けるクエリ（`KintoneQuery<T>`）
- 101 件以上の取得（カーソル API）と、100 件ごとの分割書き込みを自動で行う
- 添付ファイルのアップロードとダウンロード
- 1 つのプログラムで複数のアプリを扱える
- API トークン認証、パスワード認証、ゲストスペースに対応

## インストール

```bash
dotnet add package KintoneNetLibrary
```

## 使い方

```csharp
using KintoneNetLibrary.Application.Interfaces;
using KintoneNetLibrary.Application.UseCases;
using KintoneNetLibrary.Application.UseCases.Services;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;
using KintoneNetLibrary.Domain.Interfaces;
using KintoneNetLibrary.Infrastructure.Factories;
using KintoneNetLibrary.Infrastructure.Repositories;
using KintoneNetLibrary.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

// DI に登録する
var services = new ServiceCollection();
services.AddLogging();
services.AddHttpClient();
services.AddScoped<IKintoneApiFactory, KintoneApiFactory>();
services.AddScoped<IKintoneRepository, KintoneRepository>();
services.AddScoped<IKintoneModelCrudService, KintoneModelCrudService>();
services.AddScoped(typeof(IKintoneTypedCrudService<>), typeof(KintoneTypedCrudService<>));

using var provider = services.BuildServiceProvider();
using var scope = provider.CreateScope();

// 検索する
var customers = scope.ServiceProvider.GetRequiredService<IKintoneTypedCrudService<CustomerModel>>();
var query = new KintoneQuery<CustomerModel>().Where(x => x.Name == "株式会社サンプル");
foreach (var customer in await customers.FindAsync(kintoneQuery: query)) {
    Console.WriteLine($"{customer.RecordId}: {customer.Name}");
}

// アプリごとにモデルを定義する
public class CustomerModel : KintoneModelBase<CustomerModel> {
    public override int AppId { get; init; } = 100;
    public override KintoneAccessBase Access { get; init; }
        = new ApiTokenAccess("example.cybozu.com", "YOUR_API_TOKEN");

    [KintoneItem("CustomerName", KintoneFieldType.SingleLineText)]
    public string Name { get; set; } = string.Empty;
}
```

登録・更新・削除、添付ファイル、低レベル API の使い方は、[リポジトリの README](https://github.com/k14a/KintoneNetLibrary#readme) を参照してください。

## 関連パッケージ

- [KintoneNetLibrary.CodeGen](https://www.nuget.org/packages/KintoneNetLibrary.CodeGen): アプリのフィールド定義からモデルを生成する
- [KintoneNetLibrary.Backup](https://www.nuget.org/packages/KintoneNetLibrary.Backup): レコードと添付ファイルのバックアップとリストア

## ライセンス

MIT License
