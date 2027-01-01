namespace KintoneNetLibrary.CodeGen.Domain.Options;

/// <summary>
/// TypeScript コード生成オプション
/// </summary>
public class TypeScriptEmitterOptions : CodeEmitterOptions {
    /// <summary>
    /// 出力ファイル拡張子
    /// </summary>
    public override string FileExtension => ".ts";

    /// <summary>
    /// 言語ごとのコメント文字列
    /// </summary>
    public override string CommentPrefix => "//";
}
