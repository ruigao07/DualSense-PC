namespace DualSensePcController;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (Has(args, "--input-service"))
        {
            System.ServiceProcess.ServiceBase.Run(new DualSensePcController.Core.InputPumpService());
            return;
        }

        if (Has(args, "--input-broker"))
        {
            DualSensePcController.Core.InputBroker.Run(ValueAfter(args, "--input-broker"));
            return;
        }

        if (Has(args, "--secure-keyboard"))
        {
            SecureKeyboardHost.Run(ValueAfter(args, "--secure-keyboard"));
            return;
        }

        if (Has(args, "--install-input-service"))
        {
            Environment.ExitCode = DualSensePcController.Core.InputInstall.Run();
            return;
        }

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    static bool Has(string[] args, string flag) =>
        args.Any(arg => string.Equals(arg, flag, StringComparison.OrdinalIgnoreCase));

    static string ValueAfter(string[] args, string flag)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }

        return "";
    }
}
