# Auditoría de consultas: TER, CAT, AUT y SQL de reportes (2026-12-04)

Revisor (Sonnet), solo lectura, IT-198 (DEC-206). Completa lo que quedó sin revisar en `AUDITORIA-aislamiento-2026-12-04.md`.
Rutas relativas a `refaccionarias-platform/src/backend/Modulos/`. Sin compilar, sin pruebas y sin mutaciones.

## Resultado

No se encontraron fugas entre empresas en lo leído, ni empresa o sucursal tomadas de la petición. Hay 6 hallazgos:
2 de gravedad media, 3 bajas y 1 de defensa en profundidad.

## Hallazgos

### H1. Media — En reportes de toda la empresa, el permiso de costo se evalúa solo en la sucursal de la sesión

- Dónde: `Reportes/Reportes.Aplicacion/ConsultarReportes.cs:116` y `:160`; `Reportes.Aplicacion/ConsultarExportaciones.cs:99-103`;
  `Reportes.Aplicacion/ProcesarExportaciones.cs:221-225`.
- Qué pasa: las sucursales cubiertas se filtran por el permiso del reporte, pero `cat.costo.consultar` se toma de los permisos
  de la sesión y se aplica a todas ellas. Quien tiene el costo en una sucursal y no en otra puede recibir costo y margen de ambas.
  La descarga y la generación en segundo plano repiten el mismo criterio.
- Corrección propuesta: con `alcance=empresa`, mostrar costo solo si el permiso existe en todas las sucursales cubiertas
  (`IAlcanceDeConsulta.SucursalesConPermisoAsync`); aplicar lo mismo al descargar y al generar. En una exportación de una sola
  sucursal, evaluar el costo en la sucursal del archivo.
- Programable sin decisión: sí (opción restrictiva, coherente con SPEC-REP-001 §6.1 punto 3). La alternativa, ocultar el costo
  solo en las filas de las sucursales sin permiso, sí requiere decisión.

### H2. Media — El margen mínimo lo puede escribir un rol de consulta, y sin alcance de empresa

- Dónde: `Catalogo/Catalogo.Api/RutasDeConceptos.cs:38`; `Catalogo/Catalogo.Contratos/DeclaracionCatalogo.cs:55`;
  `Catalogo/Catalogo.Aplicacion/MargenYEquivalencias.cs:35`.
- Qué pasa: `PUT /cat/margenes-minimos` solo exige `cat.costo.consultar`. Ese permiso lo trae «Dirección (consulta)», que en la
  matriz de `permisos.md` (línea 72) figura como «C», solo consulta. Además el margen vale para toda la empresa y el permiso no
  exige alcance de empresa, a diferencia de administrar catálogo y precios. El cambio sí queda en bitácora.
- Corrección propuesta: exigir para escribir `cat.precio.administrar` (o uno nuevo, `cat.margen.administrar`, con alcance de
  empresa) además del permiso de costo.
- Programable sin decisión: no. SPEC-CAT-001 §5 declara la ruta con `cat.costo.consultar`; hay que cambiar el contrato.
- El costo de referencia del concepto no tiene este problema: escribirlo exige además `cat.producto.administrar`.

### H3. Baja — Exportación generada con costo aunque el permiso se haya perdido después de pedirla

- Dónde: `Reportes/Reportes.Aplicacion/ProcesarExportaciones.cs:208`.
- Qué pasa: al generar se recortan los permisos vigentes, pero `ConCosto` se toma del valor guardado al pedir. La descarga lo
  bloquea (`ConsultarExportaciones.cs:103`), así que no se entrega; el archivo con costo sí se genera y se guarda.
- Corrección propuesta: `ConCosto = e.ConCosto && permisos vigentes contienen cat.costo.consultar`, y guardar el valor efectivo,
  o cerrar la exportación como «permiso perdido».
- Programable sin decisión: sí.

### H4. Baja — La bitácora general no oculta los valores de costo

> **Cerrado (2026-12-04):** ya estaba resuelto por IT-158 (DEC-195, CP-CORE-59); IT-233 lo comprobó y reforzó la prueba.

- Dónde: `Core/Core.Api/RutasTransversales.cs:34` y `:109`; el costo se anota en `Catalogo/Catalogo.Aplicacion/Conceptos.cs:459-464`.
- Qué pasa: `GET /core/bitacora` exige `core.bitacora.consultar` y no se vio filtro por `cat.costo.consultar`, que el historial del
  concepto sí aplica (`Conceptos.cs:816-835`). En la matriz semilla quien consulta bitácora también ve costo; un rol propio de la
  empresa podría tener solo lo primero. Revisión parcial: no se leyó el caso de uso completo de la bitácora.
- Corrección propuesta: que cada módulo declare sus campos o acciones de costo y la consulta los omita sin el permiso.
- Programable sin decisión: sí, si SPEC-CORE-002 no dice lo contrario; el núcleo no debe nombrar permisos de CAT, va por contrato.

### H5. Baja — Las secciones de Crédito y Seguimiento de la vista única no filtran por sucursal

- Dónde: `Finanzas/Finanzas.Aplicacion/Consultas.cs:249-267`; `Crm/Crm.Aplicacion/HistorialDeSeguimiento.cs:33-39`.
- Qué pasa: filtran empresa y tercero, no sucursal; las secciones de Ventas y Fiscal sí filtran la sucursal de la sesión. El permiso
  se evalúa en la sucursal de la sesión. No cruza empresas. Puede ser intencional (el crédito es por empresa).
- Corrección propuesta: filtrar por la sucursal de la sesión, o declarar en la especificación que estas dos secciones son de empresa.
- Programable sin decisión: no.

### H6. Defensa en profundidad — Sentencias por identificador sin `empresa_id`

Todas las revisadas van precedidas de una lectura filtrada por empresa, así que no se observó fuga. Conviene agregar la condición:

- `Terceros/Terceros.Aplicacion/Terceros.cs:86`, `:89`, `:465`, `:627`.
- `Terceros/Terceros.Aplicacion/Unidades.cs:104`, `:216`, `:315`, `:461`, `:528`, `:531`.
- `Terceros/Terceros.Aplicacion/Condiciones.cs:109`, `:151`, `:221`, `:230`, `:239`.
- `Terceros/Terceros.Aplicacion/ContactosYDirecciones.cs:217`, `:259`, `:271`, `:274`, `:397`, `:436`.
- `Catalogo/Catalogo.Aplicacion/Conceptos.cs:114` (unión del sustituto), `:117`, `:121`, `:125`.
- `Catalogo/Catalogo.Aplicacion/ListasYPrecios.cs:414`, `:466`; `MargenYEquivalencias.cs:95`, `:241`.
- `Catalogo/Catalogo.Aplicacion/ConsultasCatalogoParaReportes.cs:23` (unión con unidad de medida).
- `Automotriz/Automotriz.Aplicacion/Versiones.cs:150`, `:237`, `:240`, `:293`, `:333`, `:335`.

Programable sin decisión: sí; sin cambio de comportamiento.

## Lo revisado sin hallazgo

- TER: rutas con permiso declarado; lista, detalle, duplicados, unidades, condiciones y eventos toman la empresa de la sesión. La vista
  única omite las secciones sin permiso o de módulos deshabilitados.
- CAT: conceptos, precios, márgenes, equivalencias, clasificaciones e importaciones filtran empresa. El costo se omite sin permiso en
  detalle, lista, alta, edición, historial y advertencias; la autorización de precio bajo el costo no lo revela.
- AUT: los datos compartidos se limitan a «empresa de la sesión o plataforma»; vínculos y números alternos, solo de la empresa.
  Precio y existencia en búsqueda y ficha dependen de su permiso; no se vio costo en lo revisado.
- Reportes: alcance armado en el servidor; sucursales por permiso; alcance propio forzado al usuario de la sesión; columnas, totales,
  orden y opciones de filtro sin costo para quien no lo tiene; exportaciones visibles solo para quien las pidió, dentro de su empresa.
  Las consultas de Ventas, Caja, Inventarios, Finanzas y Core parten de condiciones con empresa y sucursales.

## Sin revisar o revisado solo por muestreo

- El SQL de reportes se revisó por sus condiciones comunes y por búsqueda de líneas, no sentencia por sentencia completa.
- AUT: carga de paquetes y proceso de versiones en segundo plano. CAT: aplicación de importaciones en segundo plano.
- Sincronización, sesiones, contratos entre módulos fuera de los citados y el caso de uso completo de la bitácora.
