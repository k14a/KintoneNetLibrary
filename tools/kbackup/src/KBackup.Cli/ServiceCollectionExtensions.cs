using KBackup.Core;
using KBackup.Core.Interfaces;
using KBackup.Infrastructure;
using KintoneNetLibrary.Application.Interfaces;
using KintoneNetLibrary.Backup.Application.Interfaces;
using KintoneNetLibrary.Backup.Infrastructure.Services;
using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Infrastructure.Services;
using KintoneNetLibrary.Domain.Interfaces;
using KintoneNetLibrary.Infrastructure.Api;
using KintoneNetLibrary.Infrastructure.Factories;
using KintoneNetLibrary.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

namespace KBackup.Cli;

/// <summary>
/// kbackup が使うサービスを DI コンテナに登録する拡張メソッド。
/// </summary>
public static class ServiceCollectionExtensions {
    /// <summary>
    /// KintoneNetLibrary と kbackup のサービスを登録する。
    /// </summary>
    /// <param name="services">登録先のサービスコレクション</param>
    /// <returns>登録先のサービスコレクション</returns>
    public static IServiceCollection AddKBackup(this IServiceCollection services) {
        // KintoneNetLibrary
        services.AddTransient<IBackupService, BackupService>();
        services.AddTransient<IRestoreService, RestoreService>();
        services.AddHttpClient();
        services.AddTransient<ISchemaProvider, SchemaProvider>();
        services.AddTransient<IKintoneFieldParser, KintoneFieldParser>();
        services.AddTransient<IKintoneLayoutParser, KintoneLayoutParser>();
        services.AddTransient<IMetadataConverter, MetadataConverter>();
        services.AddTransient<IKintoneApiFactory, KintoneApiFactory>();
        services.AddTransient<IKintoneAccessFactory, KintoneAccessFactory>();
        services.AddTransient<IKintoneAppMetadataApi, KintoneAppMetadataApi>();

        // kbackup
        services.AddSingleton<IBackupUseCase, BackupUseCase>();
        services.AddSingleton<IRestoreUseCase, RestoreUseCase>();
        services.AddSingleton<KintoneRepository>();
        services.AddSingleton<IBackupKintoneRepository>(p => p.GetRequiredService<KintoneRepository>());
        services.AddSingleton<IRestoreKintoneRepository>(p => p.GetRequiredService<KintoneRepository>());

        return services;
    }
}
