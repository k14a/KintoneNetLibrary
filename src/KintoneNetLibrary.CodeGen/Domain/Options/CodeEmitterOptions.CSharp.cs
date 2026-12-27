namespace KintoneNetLibrary.CodeGen.Domain.Options;

/// <summary>
/// C# コード生成オプション
/// </summary>
public class CSharpEmitterOptions : CodeEmitterOptions {
    /// <summary>
    /// 生成するクラスの名前空間
    /// </summary>
    public string Namespace { get; set; } = "KintoneModels";

    /// <summary>
    /// record を使用するか（false の場合は class）
    /// </summary>
    /// <remarks>メインモデルだけに適用する。<see cref="UseKintoneNetLibrary"/> が true の場合は、基底クラスを継承するため常に class を生成する。</remarks>
    public bool UseRecord { get; set; } = false;

    /// <summary>
    /// partial class を生成するか
    /// </summary>
    public bool UsePartial { get; set; } = true;

    /// <summary>
    /// #nullable enable を付与するか
    /// </summary>
    public bool NullableEnabled { get; set; } = true;

    /// <summary>
    /// KintoneNetLibrary を使用するか（false の場合 pure モード）
    /// </summary>
    /// <remarks>true の場合、接続情報（Access）とアプリ ID（AppId）は生成しないため、partial class などで利用側が実装する。</remarks>
    public bool UseKintoneNetLibrary { get; set; } = true;

    /// <summary>
    /// 出力ファイル拡張子
    /// </summary>
    public override string FileExtension => ".cs";

    /// <summary>
    /// 言語ごとのコメント文字列
    /// </summary>
    public override string CommentPrefix => "//";

    /// <summary>
    /// オプションのデフォルト値を設定する
    /// </summary>
    /// <param name="appId">アプリケーションの Id</param>
    public override void EnsureDefaults(int appId) {
        base.EnsureDefaults(appId);

        // C# 固有のデフォルトが必要ならここに追加
        this.Namespace ??= "KintoneModels";
    }
}
