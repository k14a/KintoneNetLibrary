using Xunit;

// すべてのテストが 1 つのアプリを共有し、全レコードを削除するテストもあるため、並列に実行しない
[assembly: CollectionBehavior(DisableTestParallelization = true)]
