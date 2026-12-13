using System.Reflection;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: TestFramework("Plataforma.Pruebas.Integracion.Base.MarcoConHilos", "Plataforma.Pruebas.Integracion")]

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>
/// Marco de xUnit que fija cuántas clases de integración corren a la vez (IT-593): la variable <see cref="Variable"/> o, sin ella, <see cref="PorOmision"/>.
/// Se lee al correr, no al compilar, así que vale igual en la Mac, en el servidor y en la CI.
/// </summary>
public sealed class MarcoConHilos(IMessageSink sumidero) : XunitTestFramework(sumidero)
{
    public const string Variable = "PLATAFORMA_HILOS";

    public const int PorOmision = 4;

    /// <summary>Hilos que se usarán: la variable si es un entero positivo; si no, el valor por omisión.</summary>
    public static int Hilos =>
        int.TryParse(Environment.GetEnvironmentVariable(Variable), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n > 0
            ? n
            : PorOmision;

    protected override ITestFrameworkExecutor CreateExecutor(AssemblyName assemblyName) => new Ejecutor(assemblyName, SourceInformationProvider, DiagnosticMessageSink);

    private sealed class Ejecutor(AssemblyName ensamblado, ISourceInformationProvider fuentes, IMessageSink diagnosticos)
        : XunitTestFrameworkExecutor(ensamblado, fuentes, diagnosticos)
    {
        protected override void RunTestCases(IEnumerable<IXunitTestCase> testCases, IMessageSink executionMessageSink, ITestFrameworkExecutionOptions executionOptions)
        {
            executionOptions.SetValue("xunit.execution.MaxParallelThreads", Hilos);
            base.RunTestCases(testCases, executionMessageSink, executionOptions);
        }
    }
}
