using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Reportes (rep): lo que declara el módulo para las pruebas que cuentan (IT-056). Solo lectura de los datos de otros módulos; solo escribe su propia tabla de exportaciones.</summary>
public sealed record CuentasDeReportes() : CuentasDelModulo(
    "rep",
    Rutas: 6,
    Permisos: 7,
    Migraciones: [
        "0001_parametros_de_reportes:9b4da0e3bbd2",
        "0002_exportaciones:1ad96b03bba9",
    ]);
