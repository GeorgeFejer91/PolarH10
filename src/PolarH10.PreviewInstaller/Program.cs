using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace PolarH10.PreviewInstaller;

internal static class Program
{
    private const string TrustCertificateCommand = "--trust-certificate";
    private const string CertificateDownloadUri = "https://github.com/MesmerPrism/PolarH10/releases/latest/download/PolarH10.cer";
    private const string PackageDownloadUri = "https://github.com/MesmerPrism/PolarH10/releases/latest/download/PolarH10.msix";
    private const string ReleasePageUri = "https://github.com/MesmerPrism/PolarH10/releases";
    private const string DownloadDirectoryName = "PolarH10PreviewSetup";
    private const string ExpectedCertificateSubject = "CN=MesmerPrism";
    private const string PackageName = "MesmerPrism.PolarH10";

    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        try
        {
            if (args.Length == 2 && string.Equals(args[0], TrustCertificateCommand, StringComparison.OrdinalIgnoreCase))
            {
                EnsureAdministrator();
                TrustCertificate(args[1]);
                return 0;
            }

            InstallPreviewAsync().GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception exception)
        {
            ShowError(exception);
            return 1;
        }
    }

    private static async Task InstallPreviewAsync()
    {
        var downloadDirectory = Path.Combine(Path.GetTempPath(), DownloadDirectoryName);
        Directory.CreateDirectory(downloadDirectory);

        var certificatePath = Path.Combine(downloadDirectory, "PolarH10.cer");
        var packagePath = Path.Combine(downloadDirectory, "PolarH10.msix");

        using var httpClient = new HttpClient();

        await DownloadFileAsync(httpClient, CertificateDownloadUri, certificatePath);
        await DownloadFileAsync(httpClient, PackageDownloadUri, packagePath);

        using var certificate = new X509Certificate2(certificatePath);
        ValidateCertificate(certificate);

        if (!IsCertificateTrusted(certificate))
            await TrustCertificateWithElevationAsync(certificatePath);

        if (!IsCertificateTrusted(certificate))
        {
            throw new InvalidOperationException(
                "The preview signing certificate was not found in Local Machine > Trusted People after the trust step.");
        }

        await InstallPackageAsync(packagePath);
        ShowSuccess();
    }

    private static void EnsureAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);

        if (!principal.IsInRole(WindowsBuiltInRole.Administrator))
        {
            throw new InvalidOperationException(
                "Administrator permission is required to trust the preview signing certificate. " +
                "Run the setup again and accept the Windows UAC prompt.");
        }
    }

    private static async Task DownloadFileAsync(HttpClient httpClient, string sourceUri, string destinationPath)
    {
        using var response = await httpClient.GetAsync(sourceUri, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();

        var partialPath = destinationPath + ".download";
        if (File.Exists(partialPath))
            File.Delete(partialPath);

        await using (var output = File.Create(partialPath))
        {
            await response.Content.CopyToAsync(output);
        }

        File.Move(partialPath, destinationPath, overwrite: true);
    }

    private static void TrustCertificate(string certificatePath)
    {
        using var certificate = new X509Certificate2(certificatePath);
        ValidateCertificate(certificate);

        using var store = new X509Store(StoreName.TrustedPeople, StoreLocation.LocalMachine);

        store.Open(OpenFlags.ReadWrite);

        if (!ContainsCertificate(store, certificate))
        {
            // Research preview packages are self-signed, so the public cert must be trusted explicitly.
            store.Add(certificate);
        }
    }

    private static void ValidateCertificate(X509Certificate2 certificate)
    {
        if (!string.Equals(certificate.Subject, ExpectedCertificateSubject, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Unexpected signing certificate subject '{certificate.Subject}'. Expected '{ExpectedCertificateSubject}'.");
        }

        var now = DateTime.UtcNow;
        if (now < certificate.NotBefore.ToUniversalTime() || now > certificate.NotAfter.ToUniversalTime())
        {
            throw new InvalidOperationException(
                $"The preview signing certificate is not valid at the current time. Validity: {certificate.NotBefore:u} to {certificate.NotAfter:u}.");
        }
    }

    private static bool IsCertificateTrusted(X509Certificate2 certificate)
    {
        using var store = new X509Store(StoreName.TrustedPeople, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadOnly);
        return ContainsCertificate(store, certificate);
    }

    private static bool ContainsCertificate(X509Store store, X509Certificate2 certificate)
    {
        return store.Certificates
            .Find(X509FindType.FindByThumbprint, certificate.Thumbprint, validOnly: false)
            .Count > 0;
    }

    private static async Task TrustCertificateWithElevationAsync(string certificatePath)
    {
        string executablePath = Environment.ProcessPath ?? Application.ExecutablePath;
        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            Arguments = $"{TrustCertificateCommand} {QuoteProcessArgument(certificatePath)}",
            UseShellExecute = true,
            Verb = "runas"
        };

        try
        {
            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Windows did not start the elevated certificate trust helper.");
            await process.WaitForExitAsync();

            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    $"The elevated certificate trust helper failed with exit code {process.ExitCode}.");
            }
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == 1223)
        {
            throw new InvalidOperationException(
                "The certificate trust prompt was canceled. Trusting the preview certificate is required while this release channel is self-signed.",
                exception);
        }
    }

    private static async Task InstallPackageAsync(string packagePath)
    {
        string command =
            "$ErrorActionPreference = 'Stop'; " +
            "$packagePath = " + QuotePowerShellString(packagePath) + "; " +
            "try { " +
            "Add-AppxPackage -Path $packagePath -ForceApplicationShutdown -ErrorAction Stop; " +
            "Write-Output 'PolarH10 package installed.'; " +
            "} catch { " +
            "$message = $_.Exception.Message; " +
            "if ($message -match 'already installed' -or $message -match '0x80073CFB') { " +
            "Write-Output $message; " +
            "Write-Output 'PolarH10 is already installed. Treating this as success.'; " +
            "exit 0; " +
            "} " +
            "Write-Error $message; " +
            "exit 1; " +
            "}";

        var result = await RunPowerShellAsync(command);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(
                "Direct MSIX installation failed.\n\n" + result.CombinedOutput);
        }
    }

    private static async Task LaunchInstalledAppAsync()
    {
        string command =
            "$ErrorActionPreference = 'Stop'; " +
            "$package = Get-AppxPackage -Name " + QuotePowerShellString(PackageName) + " | " +
            "Sort-Object Version -Descending | Select-Object -First 1; " +
            "if ($null -eq $package) { throw 'PolarH10 is not installed for the current user.' } " +
            "Start-Process ('shell:AppsFolder\\' + $package.PackageFamilyName + '!App')";

        var result = await RunPowerShellAsync(command);
        if (result.ExitCode != 0)
        {
            MessageBox.Show(
                "PolarH10 installed, but setup could not launch it automatically.\n\n" +
                result.CombinedOutput,
                "PolarH10 Preview Setup",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private static async Task<CommandResult> RunPowerShellAsync(string command)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-ExecutionPolicy");
        startInfo.ArgumentList.Add("Bypass");
        startInfo.ArgumentList.Add("-Command");
        startInfo.ArgumentList.Add(command);

        using var process = new Process { StartInfo = startInfo };
        var output = new StringBuilder();
        var error = new StringBuilder();

        process.OutputDataReceived += (_, args) =>
        {
            if (args.Data is not null)
                output.AppendLine(args.Data);
        };
        process.ErrorDataReceived += (_, args) =>
        {
            if (args.Data is not null)
                error.AppendLine(args.Data);
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await process.WaitForExitAsync();

        return new CommandResult(process.ExitCode, output.ToString().Trim(), error.ToString().Trim());
    }

    private static void ShowSuccess()
    {
        var result = MessageBox.Show(
            "PolarH10 is installed for the current Windows user.\n\nLaunch it now?",
            "PolarH10 Preview Setup",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Information);

        if (result == DialogResult.Yes)
            LaunchInstalledAppAsync().GetAwaiter().GetResult();
    }

    private static void ShowError(Exception exception)
    {
        var message =
            "PolarH10 Preview Setup could not finish.\n\n" +
            $"{exception.Message}\n\n" +
            "The setup helper installs the MSIX package directly after trusting the preview certificate. " +
            "If the public preview release is not available yet, open the release page or use the manual installer bundle.\n" +
            $"{ReleasePageUri}";

        MessageBox.Show(
            message,
            "PolarH10 Preview Setup",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }

    private static string QuotePowerShellString(string value)
        => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static string QuoteProcessArgument(string value)
        => "\"" + value.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private sealed record CommandResult(int ExitCode, string Output, string Error)
    {
        public string CombinedOutput
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Output))
                    return Error;
                if (string.IsNullOrWhiteSpace(Error))
                    return Output;
                return Output + Environment.NewLine + Error;
            }
        }
    }
}
