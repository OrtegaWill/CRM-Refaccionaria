# Trazabilidad y aceptación E1: INV, COM, FIN y CORE (2026-12-04)

Aprobador, solo lectura, contra `main` (`5144e910`, PR 103 integrado). No se compiló, no se corrieron pruebas ni se levantó nada: «cubierto» quiere decir que hay una prueba cuyo nombre y contrato describen el caso. No repite lo anotado en `docs/huecos-pos-2026-12-03.md` (preguntas 1 a 29) ni en `docs/aceptacion/` (incluidos los hallazgos 1 a 7 de `AUDITORIA-inventario-2026-12-04.md`, en corrección como IT-142).
Rutas de prueba relativas a `refaccionarias-platform/src/backend/Pruebas/Integracion/`.

## Resultado

**Visto bueno interno con condiciones** para INV, COM, FIN y CORE en E1. Las cuatro banderas de pantalla (`inv`, `com`, `fin`, `core002`) están encendidas en `entorno.ts`. Lo que falta para «vender, facturar y cuadrar inventario solo con el sistema» es poco en código (P1 a P3) y bastante en datos del negocio (D1 a D5). La aceptación final es de Ortega y del representante del cliente de validación.

## Trazabilidad por módulo (FR y AC de E1)

| Módulo | FR de E1 | Con especificación, código y prueba | Criterios verificados aquí |
|---|---|---|---|
| CORE | 001–016, 018, 021–023 | Todos. CP-CORE-50 a 57 con prueba (`Core/OrganizacionEmpresaSucursalPruebas`, `Core/SesionPruebas`, `Transversales/PrimeraConfiguracionPruebas`, `ParametrosYCatalogosPruebas`, `ArchivosYRespaldoPruebas`; CP-CORE-57 en `instalador/pruebas/probar-respaldo-linux.sh`, que restaura en limpio y corre `verificar-datos`) | AC-CORE-05 ya cubierto: `Core/BitacoraDelCambioDePrecioPruebas.cs` (IT-135). CP-CORE-56, parcial (ver P4) |
| INV | 001–015, 017 | Todos. CP-INV-50, 51, 53 y 54 con prueba (`AjustesPruebas`/`RutasDeInventariosPruebas`, `AperturaPruebas`, `ReposicionPruebas`, `ReservasYNegativosPruebas`) | AC-INV-02 ya cubierto con traspasos: `Inventarios/PropiedadDelLibroConTraspasosPruebas.cs` (IT-135). AC-INV-06, 07 y 09 cubiertos |
| COM | 001–004, 009, 010 | 001–004 completos; CP-COM-01, 50 y 51 cubiertos (`Compras/ComprasPruebas`, `CorreccionesYDevolucionesPruebas`). **009 y 010, parciales** (P1, Q1) | AC-COM-01 cubierto (tres pruebas `AC_COM_01_…`) |
| FIN | 001–005, 012 | Todos, con estado de cuenta (`RutasDeFinanzasPruebas`) y saldos a favor | AC-FIN-01 y 03 cubiertos. **AC-FIN-02, sin su escenario** (P2) |

Al poner al día la matriz (sin tocar filas de CAT, TER ni VEN): las filas AC-CORE-05 y AC-INV-02 de «Verificación de criterios» ya no son parciales; FR-FIN-005 debe decir «sin antigüedad (V1)» y FR-COM-009 y 010 «parcial».

## Qué falta para el 100 %

### Programable

| # | Falta | Contra | Costo |
|---|---|---|---|
| P1 | **Sugerencia de compra en COM.** INV da la lista de resurtido y su pantalla avisa que «Compras la toma y descuenta lo pendiente de recibir», pero en `Modulos/Compras` no existe esa ruta ni pantalla. Hoy la sugerencia vuelve a pedir lo que ya viene en camino | FR-COM-009; SPEC-INV-002, regla 4 de resurtido | Mediana, compleja (lee INV por contrato) |
| P2 | Prueba de AC-FIN-02: límite compartido entre dos sucursales de la misma empresa (saldo en una, compra en otra). El código filtra por empresa; falta la comprobación | AC-FIN-02, BR-FIN-001 | Chica; útil antes de V1 |
| P3 | **Carga de saldos iniciales de cartera.** SPEC-FIN-001 N3 la deja para «una iteración posterior, con plantilla propia»; no está en la cola de `docs/estado.md`. Sin ella no se cumple el punto 8.4 de `checklist-liberacion.md` y el crédito arranca con saldo cero | FR-FIN-003, checklist 8.4 | Mediana, compleja (dinero) |
| P4 | Una tarea programada que falla se registra (`core_tarea_ejecucion`) pero solo el respaldo llega a la vista del administrador (semáforo). Reservas vencidas, purga y vencidos de FIN fallan en silencio. Tampoco hay reintento por política | CP-CORE-56; SPEC-CORE-002 línea 212 | Chica si se agrega al semáforo; el aviso completo es E2 (avisos) |
| P5 | Etiquetas: `FR_INV_014_el_resurtido_…` (`ReposicionPruebas`) prueba FR-INV-008/015, no el negativo; ninguna prueba lleva `CP-INV-5x`, `CP-COM-5x`, `CP-FIN-0x` ni `CP-CORE-5x` en el nombre | Trazabilidad | Mínimo |

### Decisiones del dueño (recomendación entre paréntesis)

| # | Pregunta |
|---|---|
| Q1 | FR-COM-010 en E1 pide «margen sugerido e importación de listas de proveedor»; ni US-COM-001 ni SPEC-COM-001 lo traen. ¿Pasa a V1? (Sí, con solicitud de cambio que lo anote en el requisito) |
| Q2 | FR-FIN-005 en E1 pide antigüedad por rangos; SPEC-FIN-001 la deja en V1. ¿Se confirma V1? (Sí; REP puede cubrir un reporte simple si el negocio lo pide) |
| Q3 | Reglas implementadas que siguen PROPUESTO en `reglas-negocio.md`: BR-CORE-011, BR-CORE-012, BR-INV-009, BR-COM-002, BR-FIN-003, BR-FIN-004 (BR-COM-003 ya está en la pregunta 25). (Confirmarlas) |
| Q4 | ¿El sistema arranca con cartera de clientes migrada o en cero? Decide si P3 bloquea la apertura (Migrarla) |

### Datos del negocio pendientes (bloquean la demo con datos reales, no el código)

D1 almacenes y ubicaciones reales; D2 existencias de apertura con costo (CSV ya soportado); D3 mínimos y máximos; D4 parámetros `inv.negativo_permitido`, `com.tolerancia_recepcion`, `fin.dias_gracia` y límites de ajuste por rol; D5 proveedores con código y costo por producto. Límites de crédito y saldos iniciales ya están como D5 en `OLA-CAT-TER-VEN-2026-12-04.md`.

## Guion de demo (5 minutos, cuando haya D1, D2 y D5)

1. Compra de 10 piezas con recepción parcial de 6: existencia y costo promedio en el kardex; historial de costo del proveedor.
2. Venta a crédito de 2 piezas: disponible baja, documento por cobrar con vencimiento.
3. Abono parcial en caja; estado de cuenta del cliente.
4. Devolución a proveedor de 7 de las 6 recibidas: se rechaza; de 2: sale y queda saldo a favor.
5. Conteo cíclico con diferencia; autoriza otra persona; ajuste con folio; `verificar-datos` en verde.

## Condiciones para la aceptación humana

C1 IT-142 integrada (hallazgos de inventario y compras). C2 P1 y P3 programadas, o Q1/Q4 decididas en contra. C3 D1 a D5 cargados y la demo repetida con ellos. C4 Matriz al día con lo de este documento.

## Aceptación del dueño del producto (DEC-203, 2026-12-04)

«Acepto las olas (D-09)». Las condiciones abiertas de esta acta siguen abiertas. La aceptación del representante del cliente sigue pendiente.
