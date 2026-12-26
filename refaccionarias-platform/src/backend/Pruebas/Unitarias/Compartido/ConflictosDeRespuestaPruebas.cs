using Microsoft.AspNetCore.Http;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Compartido;

/// <summary>DEC-145 punto 4 y SPEC-FIN-001: un identificador repetido, una reversa repetida y un origen con otros datos son 409; lo que ya era 409 o 422 no cambia.</summary>
public sealed class ConflictosDeRespuestaPruebas
{
    private static int Estado(string codigo) =>
        ((IStatusCodeHttpResult)RespuestasApi.ErrorDeRegla(new DefaultHttpContext(), new ErrorRegla(codigo, "mensaje"))).StatusCode!.Value;

    [Theory]
    [InlineData("fin.abono.ya_registrado")]
    [InlineData("com.compra.ya_registrada")]
    [InlineData("fin.abono.ya_revertido")]
    [InlineData("ven.documento.ya_confirmado")]
    [InlineData("inv.movimiento.origen_con_datos_distintos")]
    [InlineData("syn.emergencia.activa")]
    [InlineData("syn.emergencia.sucursal_en_linea")]
    public void Los_codigos_de_repetido_responden_409(string codigo) => Assert.Equal(409, Estado(codigo));

    [Theory]
    [InlineData("core.version_obsoleta", 409)]
    [InlineData("ter.tercero.posible_duplicado", 409)]
    [InlineData("inv.operacion.reintentable", 409)]
    [InlineData("core.no_existe", 404)]
    [InlineData("core.permiso.denegado", 403)]
    [InlineData("core.peticion_mal_formada", 400)]
    [InlineData("fin.abono.excede_adeudo", 422)]
    [InlineData("fin.saldo_favor.insuficiente", 422)]
    [InlineData("fin.abono.saldo_favor_usado", 422)]
    [InlineData("core.datos_invalidos", 422)]
    [InlineData("cat.regla.activa", 422)]
    [InlineData("syn.emergencia.no_configurada", 422)]
    public void Lo_demas_conserva_su_respuesta(string codigo, int esperado) => Assert.Equal(esperado, Estado(codigo));
}
