# IT-232 — Revisión (revisión y segunda revisión DEC-170, modo acotado)

**Veredicto: PASA.** 2026-12-04. Solo lectura, sin compilar ni correr pruebas (por encargo): la ejecución la respaldan el reporte del programador (10/10, Arquitectura 349/349) y la CI.

| # | Comprobación | Resultado |
|---|---|---|
| 1 | Exclusividad: 5 archivos contra `7ac9a399` (`Modulos/Caja/` ×3, `Pruebas/Integracion/Caja/ProcesosAbiertosDeCajaPruebas.cs`, ficha), todos en la reserva | PASA |
| 2 | CM-1 parte POS y arquitectura-modular §6 (turnos): `Caja.Aplicacion/ProcesosAbiertos.cs:18` cuenta `pos_turno` `abierto` de la empresa; registro en `CajaModulo.cs:34`; CORE lo consulta en `Modulos.cs:103-111` y responde 422 `core.modulo.procesos_abiertos` (SPEC-CORE-002 §6.4) | PASA |
| 3 | Prueba real: 422 + código + `core_modulo_habilitado` sin cambio con turno abierto; 200 tras el corte; `Timeout = 240_000` (`ProcesosAbiertosDeCajaPruebas.cs:17-45`) | PASA |
| 4 | Mutaciones de la ficha: «no declarar» muere en `:26`/`:35`; «quitar filtro de empresa» muere en `:29` (otra empresa vacía) | PASA (por lectura) |
| 5 | Aislamiento: empresa de la sesión (`Modulos.cs:105`), no del cliente; todas las sucursales, correcto porque habilitar es de la empresa (prueba `:32-38`) | PASA |
| 6 | Fronteras: Caja lee solo su tabla e implementa un contrato de CORE (POS → CORE); nada del giro; sin rutas, permisos ni migraciones nuevas | PASA |
| 7 | Datos sensibles y secretos: el detalle solo da una cuenta; datos ficticios | PASA |
| 8 | `LEEME.md` actualizado y coherente con el código | PASA |

## Dudas juzgadas
1. **Ventas en espera:** no cuentan, bien. SPEC-POS-001 (línea 193) dice que es un carrito, no un hecho: no mueve dinero ni inventario y no tiene evento; la tabla no tiene `turno_id`. Al deshabilitar se conservan (BR-CORE-008) y se recuperan al rehabilitar. La arquitectura nombra turnos, órdenes y traspasos, no carritos.
2. **Cobros pendientes:** no son de POS. El saldo por cobrar es de `ven.documento` y de FIN (su parte de CM-1, documentos con saldo); POS no puede leer esas tablas. Sin turno abierto, POS no tiene efectivo en custodia.
3. **Carrera al deshabilitar:** riesgo residual aceptado, no bloquea. El módulo habilitado se comprueba en el canal (`CanalDePeticionesMiddleware.cs:105`), fuera de la transacción de apertura, así que `FOR SHARE` solo achicaría la ventana, no la cerraría, y la duda de interbloqueo con `core_empresa FOR UPDATE` es razonable. Consecuencia acotada: un turno abierto con POS apagado no pierde dinero; el corte queda en 403 hasta rehabilitar POS (que no exige nada). Es el mismo patrón que FIS, INV y FIN; cerrarlo de verdad es un cambio de CORE (comprobación dentro de la transacción), para el coordinador si lo quiere.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).
