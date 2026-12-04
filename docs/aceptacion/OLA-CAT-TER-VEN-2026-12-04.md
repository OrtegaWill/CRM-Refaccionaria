# CAT, TER y VEN, primera entrega — Reporte del aprobador

- **Fecha:** 2026-12-04. **Versión leída:** rama `iter/tanda-e1b-2026-12-04` (`10edf326`), worktree `TANDA-E1B`. Solo lectura: no se corrieron pruebas ni se levantó nada; la CI no se consultó.
- **Veredicto interno: APROBADO CON CONDICIONES.** Lo construido cubre todos los FR de E1 de SPEC-CAT-001, SPEC-TER-001, SPEC-VEN-001, 002 y 003, con prueba por contenido. **No está al 100 %:** faltan las condiciones C1 a C6 y los datos del dueño (D1 a D7). La aceptación final es de Ortega y del representante del cliente.
- No se repite lo anotado en `docs/huecos-pos-2026-12-03.md` (preguntas 1 a 29) ni en las actas de `docs/aceptacion/`.

## Trazabilidad por módulo

| Módulo | FR de E1 | Rutas y pantallas | Pruebas que lo ejercitan | Estado |
|---|---|---|---|---|
| CAT | 001-005, 007-009, 011, 013-016 (017 es E2, DEC-116.9) | 5 grupos de rutas; 18 pantallas en `aplicacion/src/app/catalogo/` | `Integracion/Catalogo/` (9 clases), `Unitarias/Catalogo/ReglasDePrecioPruebas.cs`; AC-CAT-01 y 02 con su identificador; DEC-116.1 a 116.10 con prueba propia | Cubierto salvo C1 |
| TER | 001-013 | 5 grupos; 16 pantallas en `terceros/` | `Integracion/Terceros/` (3 clases), `Transversales/ArchivosDeCatalogoYTercerosPruebas.cs`; AC-TER-01 y 02 con identificador | Cubierto; ver C4 |
| VEN | 001-010, 014-016, 019 (013 adelantado, acta OLA-POS) | precios, documentos, cotizaciones, devoluciones, anticipos, reglas; 40 piezas en `ventas/` | `Integracion/Ventas/` y `Unitarias/Ventas/`; AC-VEN-02 a 09 ya verificados en la matriz | Cubierto salvo C3 |

## Condiciones (lo programable o documental)

| # | Gravedad | Qué falta | Quién |
|---|---|---|---|
| C1 | Alta | CP-CAT-52 / FR-CAT-016 pide búsqueda en 1 s con **50,000** conceptos; `ConceptosPruebas.NFR_CAT_rendimiento_…` mide con **10,000**. `VolumenDeMostradorPruebas` usa 50,000 pero mide agregar línea, no la búsqueda del catálogo | Programador (prueba de volumen) |
| C2 | Media | La matriz de CAT, TER y VEN solo cita iteraciones (IT-023/028, IT-040/047/050/051), no pruebas. Ninguna prueba lleva CP-CAT-01/02/50/51/52, CP-TER-01/02/50/51/53, CP-VEN-01 a 09, 50 a 52, aunque el contenido existe (p. ej. `BR_CAT_001_el_codigo_interno_…` = CP-CAT-50; `BR_CAT_005_…` = CP-CAT-51; `SPEC_TER_001_8_una_unidad_repetida_…` = CP-TER-53; `UC_VEN_01_una_venta_en_espera_…` = CP-VEN-50 en parte). Hace falta una sección de verificación como la de POS y FIS | Coordinador |
| C3 | Media | Identificadores usados con otro sentido: `AC_VEN_01_…` prueba la confirmación atómica, no «solo el mayor descuento»; `AC_VEN_08_…` prueba anticipos, no la cancelación con reversa. El contenido de AC-VEN-08 sí está (`BR_VEN_009`, `AC_VEN003_una_cancelacion_reembolsa_…`) | Programador (renombrar) |
| C4 | Baja | Alcance adelantado sin solicitud de cambio: el cambio de propietario de unidad (rutas, pantalla `propietarios.ts`, AC-TER-02) está construido aunque DEC-116.14 lo deja en E2. No hace daño; falta registrarlo | Coordinador |
| C5 | Baja | Especificación desfasada: SPEC-VEN-001 §6 paso 6 dice «dos decimales por línea» y DEC-142 dice «sin redondear por línea» (así está programado); SPEC-CAT-001 §5 conserva las 20 dudas como abiertas aunque DEC-115/116 las resolvieron, y su §5.1 no lista impuestos, márgenes mínimos ni plantilla (sí están en `catalogo-api.md`); SPEC-TER-001 §5 no lista tipos de unidad | Coordinador (SC) |
| C6 | Media | CP-VEN-50 (venta en espera sin folio y sin afectar existencias) solo se prueba en interfaz y en concurrencia de recuperación; ninguna integración comprueba «sin folio ni existencias» | Programador |

## Decisiones y datos del dueño (no programables)

| # | Qué | Efecto si no llega |
|---|---|---|
| D1 | AC-VEN-01 literal usa una promoción de 12 %, y las promociones son V1. Reescribir el criterio para E1 (cliente contra manual), con solicitud de cambio | E1 sin criterio verificable de descuento |
| D2 | Orden de desempate de descuentos y fórmula del margen siguen PROPUESTOS (SPEC-VEN-001 §6, N3) | Se usa la propuesta |
| D3 | Listas de precios y márgenes mínimos reales (DP-26); topes de descuento por puesto | Todo descuento pide autorización (DEC-133.8) |
| D4 | Vigencia por omisión de la cotización (SPEC-VEN-002 §12.1) | Parámetro sin valor real |
| D5 | Política de devoluciones: piezas que no se aceptan, eléctricos (DP-20); límites de crédito y saldos iniciales | Devolución y crédito sin dato real |
| D6 | Fuente del catálogo real (~50,000 piezas) y plantilla de captura existente (X-08) | **Bloquea la demo con datos reales** |
| D7 | El contador valida el redondeo de DEC-142 antes de facturar | Riesgo fiscal al encender `fis` |

## Demo de 5 minutos (propuesta; no se ejecutó)

Con `herramientas/recorrido/recorrido.mjs` (venta, cotizaciones, devoluciones) y servidor Release: 1) alta de un proveedor y luego el mismo RFC como cliente: una sola ficha (AC-TER-01); 2) importar 100 conceptos con 2 códigos repetidos: nada se aplica (AC-CAT-02); 3) cotizar a 100.00, cambiar el precio a 120.00, convertir: la venta conserva 100.00 y una nueva toma 120.00 (AC-CAT-01, AC-VEN-06); 4) venta con faltante: obliga a decidir (AC-VEN-07); 5) devolver 3 de 4 y luego intentar 2: rechazo (AC-VEN-09); 6) cancelar con autorización: entrada que referencia la salida (AC-VEN-08). **Hoy sería con datos inventados:** sin D6 no hay demo con datos del cliente.

## Criterio de la entrega

Acerca a E1 («vender, facturar y cuadrar inventario solo con el sistema»): maestros, precio con vigencia, venta atómica, cotización y corrección ya operan juntos. Lo que impide decir «solo con el sistema» es de negocio (D3, D5, D6), no de código.

## Decide Ortega

1. D1 y D2. 2. Cuándo llegan D3 a D6. 3. Si acepta C4 como adelanto de E2. 4. Aceptar CAT, TER y VEN con condiciones o al cerrarlas.

## Aceptación del dueño del producto (DEC-203, 2026-12-04)

«Acepto las olas (D-09)». Las condiciones abiertas de esta acta siguen abiertas. La aceptación del representante del cliente sigue pendiente.
