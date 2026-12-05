# Hallazgos 2026-12-05: reportes (REP), seguimiento (CRM) y eventos (SYN)

Auditoría por lectura de `main`, sin compilar ni ejecutar: nada se reprodujo. Alcance: SPEC-REP-001 §6.1,
SPEC-CRM-001 §6.1 (reglas y pantallas, no permisos) y la bandeja de salida. No repite lo anotado en
`docs/iteraciones/` ni en los otros hallazgos (cotejo por palabras clave).

Rutas: `S/` = `refaccionarias-platform/src/backend/Modulos/`; `P/` = `refaccionarias-platform/src/frontend/aplicacion/src/app/`.

## H-1 (media). Cambiar la agrupación con una columna ordenada deja el reporte en 422
- **Dónde:** `P/reportes/reporte.ts:493` (`poner`) no revisa `orden`; `:568` (`ordenPedido`) lo sigue mandando.
- **Criterio:** SPEC-REP-001 §6.1 punto 1 (una clave de orden ajena al reporte o agrupación es 422 `core.datos_invalidos`) y punto 6 (agrupación y filtros propios de la pantalla común).
- **Escenario:** en `ventas` agrupado por `producto`, ordenar por la columna de producto; cambiar «Agrupar por» a `dia` y consultar. Sale 422, la tabla desaparece (`respuesta` queda nula) y no hay encabezado para quitar el orden. «Reintentar» repite lo mismo y, como `orden` queda en la dirección, recargar también.
- **Corrección mínima:** en `poner`, si `clave === 'agrupar'`, hacer `this.orden.set(null)`.
- **Archivos:** `P/reportes/reporte.ts` y su prueba. **Simple.**

## H-2 (baja). La exportación desde la pantalla pierde el orden
- **Dónde:** `P/reportes/reporte.ts:634` llama `api.exportar(clave, this.construir(), formato)`; `construir()` no incluye `orden` y `exportar` (`bibliotecas/nucleo/reportes/reportes.servicio.ts`) tampoco lo agrega.
- **Criterio:** SPEC-REP-001 §6.1 punto 4: el archivo se pide como la consulta (sin `pagina` ni `tamano`) y lleva el mismo orden.
- **Escenario:** ordenar `existencias` por `-existencia` y exportar: el archivo sale en el orden por omisión.
- **Corrección mínima:** pasar `{ ...this.construir(), orden }` cuando `ordenPedido()` no sea nulo (depende de H-1 para no mandar un orden de otra agrupación).
- **Archivos:** `P/reportes/reporte.ts` y su prueba. **Simple.**

## H-3 (media). Ordenar por una columna de persona no ordena
- **Dónde:** `S/Reportes/Reportes.Aplicacion/ReportesDeVentas.cs:15` entrega la persona como objeto anónimo; `ReportesDeInventario.cs:61` solo compara `string` e `IComparable`, y para lo demás devuelve 0. Afecta `cobros` por cajero (`ReportesDeCaja.cs:118`), `negativos` por autorizador (`ReportesDeInventario.cs:351`) y `reservas` por creador (`:388`). Con `alcance=empresa`, `EjecucionDeReportes.cs:183` compara el texto del objeto, que empieza por el identificador.
- **Criterio:** SPEC-REP-001 §6.1 puntos 1 y 6 (`orden` admite una clave de columna; se ordena desde el encabezado).
- **Escenario:** `reservas?orden=creadaPor` y `orden=-creadaPor` responden 200 con las filas ordenadas solo por los desempates; la flecha de la pantalla indica un orden que no existe.
- **Corrección mínima:** un tipo propio para la persona (mismo JSON `{ id, nombre }`) que implemente `IComparable` por nombre; sirve a los dos comparadores.
- **Archivos:** `ReportesDeVentas.cs` y prueba unitaria. **Simple.**

## H-4 (baja). «Ventas por forma de pago» ignora el orden pedido
- **Dónde:** `S/Reportes/Reportes.Aplicacion/ReportesDeCaja.cs:280` ordena siempre por `-cobradoNeto`.
- **Criterio:** SPEC-REP-001 §6.1 punto 1 (orden por la clave pedida).
- **Escenario:** `ventas?agrupar=formaPago&orden=formaPago` responde en orden de importe, en pantalla y en el archivo.
- **Corrección mínima:** usar `contexto.Pagina.Orden ?? "-cobradoNeto"`, dejando «Sin movimiento de caja» al final.
- **Archivos:** `ReportesDeCaja.cs` y prueba. **Simple.**

## H-5 (baja; solo API en E1). `cartera` de toda la empresa suma varias veces el saldo a favor
- **Dónde:** `S/Reportes/Reportes.Dominio/ReportesDeCajaDefinidos.cs:56` declara `saldoAFavor` como `Suma`. FIN lo calcula por empresa y cliente, sin sucursal (`Finanzas.Aplicacion/ConsultasCarteraParaReportes.cs`), y `alcance=empresa` ejecuta sucursal por sucursal.
- **Criterio:** SPEC-REP-001 §2.4 (`limite` y `saldoAFavor` son de la empresa) y §6.1 punto 1 (totales sobre todo el filtro).
- **Escenario:** un cliente con adeudo en dos sucursales y 100 a favor: `totales.saldoAFavor` = 200. La pantalla no ofrece este alcance en E1 (T10).
- **Corrección mínima:** declararlo `TotalDeReporte.DeTodo("saldoAFavor", …)`, que lo pide con todas las sucursales juntas y agrupa por cliente. Las filas siguen una por sucursal con la cifra de empresa.
- **Archivos:** `ReportesDeCajaDefinidos.cs` y prueba de alcance. **Simple** (cifra de dinero: con prueba).

## H-6 (baja). `sinCosto` cuenta saldos, no productos
- **Dónde:** `S/Reportes/Reportes.Aplicacion/ReportesDeInventario.cs:177` suma uno por fila (producto y almacén).
- **Criterio:** SPEC-REP-001 §2.3, `existencias`: «`sinCosto` (productos con existencia y costo nulo o cero)».
- **Escenario:** un producto sin costo con existencia en dos almacenes: «Productos sin costo» = 2.
- **Corrección mínima:** juntar los `conceptoId` en un conjunto y totalizar su tamaño.
- **Archivos:** `ReportesDeInventario.cs` y prueba. **Simple.**

## H-7 (baja). «Sin responsable activo» con tareas cerradas da una lista equivocada
- **Dónde:** `S/Crm/Crm.Aplicacion/Tareas.cs:214` deduce los responsables solo de tareas abiertas y filtra con ellos aunque `estado=cerrada`; la validación (`:177`) no lo impide y `P/crm/tareas.ts:86` deja marcar la casilla en «Cerradas».
- **Criterio:** SPEC-CRM-001 §6.1 punto 5, ruta 5: «`sinResponsable`: abiertas cuyo responsable ya no puede atender».
- **Escenario:** una persona dada de baja con todas sus tareas cerradas y ninguna abierta: la lista sale vacía; otra con una abierta sí muestra sus cerradas. El resultado depende de algo ajeno a lo pedido.
- **Corrección mínima:** 422 `core.datos_invalidos` si `sinResponsable` llega con `estado=cerrada` (como `vencimiento`), y en la pantalla ocultar la casilla y apagarla al pasar a «Cerradas».
- **Archivos:** `Tareas.cs`, `P/crm/tareas.ts` y pruebas. **Simple.**

## Eventos y SYN
Sin defectos demostrables en `BandejaDeSalida.cs` (acumulado, orden, secuencia sin huecos, purga) ni en los
eventos de CRM y de las exportaciones de REP. No se recorrió caso por caso la publicación en los demás
módulos (regla dura 11): queda sin verificar.

## Reparto
- A: H-1 y H-2 (pantallas de reportes).
- B: H-3 a H-6 (servidor REP; archivos de Reportes).
- C: H-7 (CRM, servidor y pantalla).
