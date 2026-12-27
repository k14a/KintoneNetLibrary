using KintoneNetLibrary.CodeGen.Domain.Enums;
using KintoneNetLibrary.CodeGen.Domain.Models;

namespace KintoneNetLibrary.CodeGen.Application.Interfaces;

/// <summary>
/// 名前変換ファクトリインターフェース
/// </summary>
public interface INameConverterFactory {
    /// <summary>
    /// 名前変換の作成
    /// </summary>
    /// <param name="lang">生成するコードの言語</param>
    /// <param name="nameTable">適用する変換テーブル（省略可能）</param>
    /// <returns>作成された名前変換</returns>
    INameConverter Create(GenerateLanguages lang, NameTable? nameTable = null);
}
