using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Reportes (rep): lo que declara el módulo para las pruebas que cuentan (IT-056). Solo lectura de los datos de otros módulos; solo escribe su propia tabla de exportaciones.</summary>
public sealed record CuentasDeReportes() : CuentasDelModulo(
    "rep",
    Rutas: 7,
    Permisos: 10,
    Migraciones: [
        "0001_parametros_de_reportes:9b4da0e3bbd2",
        "0002_exportaciones:1ad96b03bba9",
        "0003_parametro_rangos_de_antiguedad:ac637b23a935",
        "0004_llaves_foraneas:d3a221f0625a",
    ]);
