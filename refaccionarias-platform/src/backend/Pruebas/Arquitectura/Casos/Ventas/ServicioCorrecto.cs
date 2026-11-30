namespace Plataforma.Pruebas.Arquitectura.Casos.Ventas.Aplicacion;

/// <summary>Caso correcto: Ventas depende de Terceros en el grafo y usa solo su contrato.</summary>
public static class ServicioCorrecto
{
    public static Terceros.Contratos.IConsultaTerceros? Obtener() => null;
}
