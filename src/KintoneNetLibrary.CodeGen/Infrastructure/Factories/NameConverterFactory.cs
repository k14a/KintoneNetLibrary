using KintoneNetLibrary.CodeGen.Application.Emitters;
using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Domain.Enums;
using KintoneNetLibrary.CodeGen.Domain.Models;
using Microsoft.Extensions.DependencyInjection;

namespace KintoneNetLibrary.CodeGen.Infrastructure.Factories;

/// <summary>
/// 名前変換ファクトリ
/// </summary>
public class NameConverterFactory(IServiceProvider provider) : INameConverterFactory {
    private readonly IServiceProvider _provider = provider;

    /// <summary>
    /// 名前変換の作成
    /// </summary>
    /// <param name="lang">生成する言語</param>
    /// <param name="nameTable">適用する変換テーブル（省略可能）</param>
    /// <returns>指定された言語の名前変換</returns>
    /// <exception cref="NotSupportedException">サポートされていない言語が指定された場合にスローされます</exception>
    public INameConverter Create(GenerateLanguages lang, NameTable? nameTable = null) {
        var converter = (INameConverter)(lang switch {
            GenerateLanguages.CSharp => this._provider.GetRequiredService<CSharpNameConverter>(),
            GenerateLanguages.Python => this._provider.GetRequiredService<PythonNameConverter>(),
            GenerateLanguages.TypeScript => this._provider.GetRequiredService<TypeScriptNameConverter>(),
            GenerateLanguages.Go => throw new NotImplementedException($"未実装の言語です: {lang}"),
            GenerateLanguages.Java => throw new NotImplementedException($"未実装の言語です: {lang}"),
            _ => throw new NotSupportedException($"対応していない言語です: {lang}")
        });

        // ★ 変換テーブルが指定されていて、かつ適用可能なら適用する
        if (nameTable != null && converter is INameTableApplicable applicable) {
            applicable.LoadNameTable(nameTable);
        }

        return converter;
    }
}
