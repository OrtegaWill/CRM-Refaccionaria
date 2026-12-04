using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Verificacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// BR-CORE-006 en <c>verificar-datos</c> (PI-PLA-06; revisión de IT-137): los folios internos de <c>fis_comprobante</c> se contrastan con su serie de CORE, por tipo
/// (<c>fis.ingreso</c>, <c>fis.global</c>, <c>fis.egreso</c>; SPEC-FIS-001 §6.1, punto 2). Un folio que la serie volvería a entregar es una falla. Códigos escritos aquí (L4).
/// </summary>
public sealed class FoliosEnLaVerificacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_006_los_folios_de_fis_comprobante_se_contrastan_con_su_serie()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await m.ComprobanteAsync();
        await m.ComprobanteAsync();

        var sana = await VerificarDatosPruebas.VerificarAsync(m.E.Cadena);

        Assert.Contains("pasa  fis.folios.fis_comprobante.ingreso: revisados=2 fallas=0", sana.Texto, StringComparison.Ordinal);
        Assert.Contains("pasa  fis.folios.fis_comprobante.global: revisados=0 fallas=0", sana.Texto, StringComparison.Ordinal);
        Assert.Contains("pasa  fis.folios.fis_comprobante.egreso: revisados=0 fallas=0", sana.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("FALLA fis.", sana.Texto, StringComparison.Ordinal);

        // Una restauración que deja la serie atrás: el segundo folio (S1F-000002) se volvería a entregar.
        await m.E.EjecutarAsync("UPDATE core_serie_folio SET siguiente = 2, folios_emitidos = 1 WHERE tipo_documento = 'fis.ingreso'");

        var rota = await VerificarDatosPruebas.VerificarAsync(m.E.Cadena);

        Assert.True(rota.Salida == 1, rota.Texto);
        Assert.Contains("FALLA fis.folios.fis_comprobante.ingreso: revisados=2 fallas=1", rota.Texto, StringComparison.Ordinal);
        Assert.Contains("adelante de la serie S1F-000002", rota.Texto, StringComparison.Ordinal);
        Assert.Contains("pasa  fis.folios.fis_comprobante.egreso: revisados=0 fallas=0", rota.Texto, StringComparison.Ordinal);
    }
}
