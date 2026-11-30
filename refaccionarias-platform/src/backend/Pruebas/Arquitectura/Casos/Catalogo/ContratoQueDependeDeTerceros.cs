namespace Plataforma.Pruebas.Arquitectura.Casos.Catalogo.Contratos;

/// <summary>VIOLACIÓN DELIBERADA de (b): Catálogo no depende de Terceros en el grafo, aunque use solo su contrato.</summary>
public interface IContratoQueDependeDeTerceros
{
    Terceros.Contratos.IConsultaTerceros Obtener();
}
