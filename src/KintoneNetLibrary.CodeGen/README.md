# KintoneNetLibrary.CodeGen

kintone アプリのフィールド定義を取得し、[KintoneNetLibrary](https://www.nuget.org/packages/KintoneNetLibrary) のモデル（C#）や、Python、TypeScript、Go のコードを生成するライブラリです。

- 対象: .NET 10 以降
- 出力できる言語: C#、Python、TypeScript、Go

## インストール

```bash
dotnet add package KintoneNetLibrary.CodeGen
```

## 使い方

```csharp
using KintoneNetLibrary.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Application.Emitters;
using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Domain.Enums;
using KintoneNetLibrary.CodeGen.Domain.Options;
using KintoneNetLibrary.CodeGen.Infrastructure.Factories;
using KintoneNetLibrary.CodeGen.Infrastructure.Services;
using KintoneNetLibrary.Domain.Interfaces;
using KintoneNetLibrary.Infrastructure.Api;
using KintoneNetLibrary.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

// DI に登録する
var services = new ServiceCollection();
services.AddLogging();
services.AddHttpClient();
services.AddTransient<IKintoneFieldParser, KintoneFieldParser>();
services.AddTransient<IKintoneLayoutParser, KintoneLayoutParser>();
services.AddTransient<IKintoneAppMetadataApi, KintoneAppMetadataApi>();
services.AddTransient<IMetadataConverter, MetadataConverter>();
services.AddTransient<ISchemaProvider, SchemaProvider>();
services.AddTransient<ITypeMapperFactory, TypeMapperFactory>();
services.AddTransient<IXmlCommentBuilder, CSharpXmlCommentBuilder>();
services.AddTransient<ISubTableEmitter, CSharpSubTableEmitter>();
services.AddTransient<IHelperClassEmitter, CSharpHelperClassEmitter>();
services.AddTransient<CSharpNameConverter>();
services.AddTransient<INameConverterFactory, NameConverterFactory>();
services.AddTransient<ICodeEmitter, CSharpCodeEmitter>();
services.AddTransient<ICodeEmitterFactory, CodeEmitterFactory>();

using var provider = services.BuildServiceProvider();

// フィールド定義を取得する
var schema = await provider.GetRequiredService<ISchemaProvider>()
    .GetSchemaAsync("example.cybozu.com", "YOUR_API_TOKEN", appId: 100);

// C# のモデルを生成する
var options = new CSharpEmitterOptions { Namespace = "MyApp.Models", MainClassName = "CustomerModel" };
var converter = provider.GetRequiredService<INameConverterFactory>().Create(GenerateLanguages.CSharp);
var result = provider.GetRequiredService<ICodeEmitterFactory>()
    .Create(GenerateLanguages.CSharp)
    .Emit(schema, options, converter);

File.WriteAllText("CustomerModel.cs", result.MainModelCode);
foreach (var subTable in result.SubTableModels) {
    File.WriteAllText($"{subTable.ClassName}.cs", subTable.Code);
}
```

生成したモデルには接続情報（`Access`）とアプリ ID（`AppId`）が含まれないため、partial class などで実装してください。

## ライセンス

MIT License
