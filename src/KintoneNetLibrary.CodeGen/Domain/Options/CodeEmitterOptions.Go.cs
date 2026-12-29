namespace KintoneNetLibrary.CodeGen.Domain.Options;

/// <summary>
/// Go コード生成オプション
/// </summary>
public class GoEmitterOptions : CodeEmitterOptions {
    /// <summary>
    /// 生成するパッケージ名
    /// </summary>
    public string PackageName { get; set; } = "kintonemodels";

    /// <summary>
    /// 出力ファイル拡張子
    /// </summary>
    public override string FileExtension => ".go";

    /// <summary>
    /// 言語ごとのコメント文字列
    /// </summary>
    public override string CommentPrefix => "//";
}
