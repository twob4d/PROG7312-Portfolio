using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography.X509Certificates;

namespace SmartX.Services;

public sealed class AttachmentProtectionKeys
{
    public IDataProtectionProvider Provider { get; }
    public AttachmentProtectionKeys(IConfiguration configuration, IHostEnvironment environment)
    {
        string directory = Path.Combine(Path.GetFullPath(configuration["Storage:Path"] ?? "App_Data"), "attachment-keys");
        Provider = DataProtectionProvider.Create(new DirectoryInfo(directory), builder =>
        {
            builder.SetApplicationName("SmartX.EncryptedFiles.v1");
            if (OperatingSystem.IsWindows()) builder.ProtectKeysWithDpapi();
            else if (configuration["Storage:KeyCertificatePath"] is string certificatePath)
                builder.ProtectKeysWithCertificate(X509CertificateLoader.LoadPkcs12FromFile(certificatePath,
                    configuration["Storage:KeyCertificatePassword"]));
            else if (environment.IsProduction())
                throw new InvalidOperationException("Non-Windows production storage requires Storage:KeyCertificatePath for encrypted keys.");
        });
    }
}
