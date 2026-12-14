using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>
/// Cuentas de Taller (tal): lo que declara el módulo para las pruebas que cuentan (IT-388, OC-06). 80 rutas: 18 de OC-07 (órdenes, recepción, listas, campos y borradores), 9 de OC-08 (técnicos, bahías, asignaciones), 9 de OC-09 (hallazgos, borrador y líneas) 5 de OC-10 (enviar, descartar, consultar e imprimir versiones) y 3 de OC-11 (registrar y consultar la autorización del cliente y calcular lo elegido, que no lleva idempotencia: solo calcula) y 6 de OC-12 (solicitar surtido, pendientes de surtir, listar y registrar entregas, devolver y ajustar lo requerido) y 2 de OC-14 (sustituir y completar reservas) y 11 de OC-15 (actividades, mis actividades, iniciar, pausar, terminar, cancelar, corregir tramo, incidencias, terminar el trabajo y cancelar una línea de mano de obra) y 2 de OC-16 (cancelar la orden y clasificar lo que no regresa) y 2 de OC-17 (registrar y consultar el control de calidad) y 1 de IT-557 (líneas sin importes) y 2 de OC-18 (condiciones de cierre y cerrar) y 1 de OC-18b (cobro complementario) y 3 de OC-19a (previo a entregar, pasar a crédito y entregar) y 3 de OC-19b (comprobante de entrega, garantías y reingresos) y 1 de IT-567 (usuarios asignables como técnico) y 2 de OC-20 (tablero y expediente); 22 permisos de permisos.md §3.4;
/// las migraciones se declaran con su huella para que editarla una vez integrada haga fallar la prueba.
/// </summary>
public sealed record CuentasDeTaller() : CuentasDelModulo(
    "tal",
    Rutas: 80,
    Permisos: 22,
    Migraciones: ["0001_orden_recepcion_y_listas:99210bd5c6ff", "0002_tecnicos_bahias_y_asignaciones:75fcfde7c88c", "0003_hallazgos_lineas_presupuesto_y_autorizacion:f7a6ad36778d",
        "0004_surtido_y_entregas_de_refacciones:22443a810553",
        "0005_sustitucion_de_lineas:d15c9ed1feb7", "0006_actividades_y_tramos:3914c80e4148",
        "0007_consumo_no_cobrado:34386af0d01f",
        "0008_control_de_calidad:e41203e469cb",
        "0009_cierre_tecnico:bd91e511ad9f",
        "0010_entrega_y_garantias:1bcef7b6612c",
        "0011_origen_del_precio:4b18086d2465"],
    EscriturasSinIdempotencia: ["POST /api/v1/tal/ordenes/{id:guid}/presupuestos/{version}/calcular"]);
