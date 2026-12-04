# Seguimiento de las seis auditorías del 2026-12-04 (IT-193)

Solo lectura del código sobre `8b1f40a3`, sin compilar ni ejecutar. «Corregido» quiere decir que el arreglo se leyó en el código; no que sus pruebas se hayan corrido aquí. La iteración citada sale de las fichas.

Rutas: `M/` = `refaccionarias-platform/src/backend/Modulos/`; `P/` = `.../src/backend/Pruebas/Integracion/`; `F/` = `.../src/frontend/aplicacion/src/app/`; `I/` = `refaccionarias-platform/instalador/`.

## Resumen

31 hallazgos numerados: **27 corregidos**, **4 abiertos** (uno de ellos parcial). Ninguno de los 4 se puede programar hoy sin una decisión o aprobación. Los restos programables están en la última sección.

## Aislamiento, permisos y bitácora

| Hallazgo | Estado | Evidencia |
|---|---|---|
| Primera parte (sin hallazgos); riesgo: permiso comprobado dentro del caso de uso sin prueba de 403 | Cubierto en lo localizado | `P/Caja/PermisosDentroDelCasoDeCajaPruebas.cs:20,41`; `P/Inventarios/PermisosDentroDelCasoDeAlmacenesPruebas.cs:19`; `P/Ventas/AutorizacionesYReglasDeVentaPruebas.cs:270-273`; `P/Caja/ReembolsosPruebas.cs:422-429` |
| 1. Autorización de movimiento manual sin el motivo | Corregido (IT-129) | `M/Inventarios/Inventarios.Aplicacion/MovimientoManual.cs:30-31` |
| 2. Parámetros de nivel organización | **Abierto, necesita aprobación** | `M/Core/Core.Aplicacion/Transversales/Parametros.cs:119-137` no exige alcance de organización; el permiso pide alcance de empresa (`M/Core/Core.Contratos/DeclaracionCore.cs:46`). D-20 aceptada (DEC-204), enmienda de SPEC-CORE-002 sin aprobar (`docs/borradores/fichas-dec204.md`, ficha B) |

## Dinero

| Hallazgo | Estado | Evidencia |
|---|---|---|
| H1. Orden de bloqueo entre cobro y reembolso; rutas sin reintento | Corregido (IT-145) | `M/Caja/Caja.Aplicacion/Cobros.cs:249-255`; `M/Caja/Caja.Api/RutasDeCobros.cs:46,79,83` |

## Instalador y lista de liberación

| Hallazgo | Estado | Evidencia |
|---|---|---|
| A1. Actualización cortada | Corregido (IT-155; pruebas de Windows en IT-168) | `I/linux/instalar.sh:144-156,521-523`; `I/windows/instalar.ps1:113-125,544-548,760` |
| A2. Respaldo previo con el servicio en marcha | Corregido (IT-155) | `I/linux/instalar.sh:732-734`; `I/windows/instalar.ps1:754-755` |
| A3. Excepciones en Windows sin restauración | Corregido (IT-155) | `I/windows/instalar.ps1:763-768`. No se localizó prueba de un servicio que no arranca; sí de migración rota y de verificación fallida (`I/pruebas/probar-windows.ps1:262,281`) |
| A4. Restaurar código de sucursal largo | Corregido (IT-155, IT-168) | `I/linux/instalar.sh:185-187`; `I/windows/instalar.ps1:158-159` |
| A5. Permisos de la carpeta raíz en Windows | **Abierto, necesita decisión** | `I/windows/instalar.ps1:181-205` protege subcarpetas; no se halló protección explícita de la raíz. IT-155 no lo hizo porque la especificación no lo exige |
| A6. Parámetros distintos al actualizar | Corregido para base, MySQL y servicio (IT-155) | `I/linux/instalar.sh:158-167`; `I/windows/instalar.ps1:129-138`. Resto por decidir: puerto de la aplicación y opciones de respaldo se guardan (`instalar.sh:626`) pero no se comparan |
| M1. Cuenta de la recuperación manual | Corregido (IT-155) | `I/LEEME.md:181` |
| M2. Disparo del flujo `instalador` | Corregido (IT-155) | `.github/workflows/instalador.yml:17-19` |
| M3. Sin ejecución diaria | Corregido (IT-169) | `.github/workflows/backend.yml:26-30`. La evidencia de siete corridas se junta con el tiempo; no se consultó |
| M4. Etiqueta y artefactos archivados | **Abierto en parte** (IT-187) | `.github/workflows/liberacion.yml:6,86-101`: hay flujo y archivo por 90 días. Falta: paquetes sin catálogos (necesita decidir su origen) y primera corrida real |
| M5. `PI-PLA-02` y `04` sin referencia | Corregido (IT-169) | `P/Transversales/PlataformaSinExtensionesPruebas.cs:73`; `P/Transversales/ModulosPruebas.cs:13` |

## Inventarios y Compras

| Hallazgo | Estado | Evidencia |
|---|---|---|
| 1. Devolución a proveedor y existencia negativa | Corregido (IT-142) | `M/Compras/Compras.Aplicacion/Devoluciones.cs:197-202`; `M/Inventarios/Inventarios.Aplicacion/Libro.cs:409` |
| 2. Compensación sobre piezas reservadas | Corregido (D-01, DEC-195) | `M/Inventarios/Inventarios.Aplicacion/ContratosEnProceso.cs:215,252` |
| 3. Dos conteos aplican la diferencia dos veces | Corregido (D-02, DEC-195 y 196) | `M/Inventarios/Inventarios.Aplicacion/Conteos.cs:264,644-647`. Por DEC-196, un ajuste manual posterior al cierre no bloquea |
| 4. Un producto en dos conteos por captura | Corregido (IT-142) | `Conteos.cs:427-431` |
| 5. Aprobar lo propio a través del 428 | Corregido (IT-142) | `M/Inventarios/Inventarios.Aplicacion/Ajustes.cs:354-356`; `Conteos.cs:678-680`. Resto menor: ver R1 |
| 6. Motivo no ligado a la autorización | Corregido (IT-142) | `Ajustes.cs:331`; `Conteos.cs:658` |
| 7. Línea repetida al recibir un traspaso | Corregido (IT-142) | `M/Inventarios/Inventarios.Aplicacion/Traspasos.cs:487-488` |

La observación de diseño sobre la diferencia al cierre de un conteo no era un defecto y no se cuenta.

## Núcleo

| Hallazgo | Estado | Evidencia |
|---|---|---|
| 1. Costo visible en la bitácora | Corregido (IT-158, DEC-195) | `M/Core/Core.Aplicacion/Transversales/Bitacora.cs:53,109-131`; `M/Catalogo/Catalogo.Api/CatalogoModulo.cs:21` |
| 2. Tope de activación con peticiones simultáneas | Corregido (IT-157) | `M/Sincronizacion/Sincronizacion.Aplicacion/CasosDeUsoDeActivacion.cs:53-55`; `M/Sincronizacion/Sincronizacion.Infraestructura/Repositorios/Repositorios.cs:162` |
| 3. Archivo de entidad de empresa visible solo en una sucursal | **Abierto, necesita decisión o turno** | `M/Core/Core.Aplicacion/Transversales/Archivos.cs:222,286`. En cola en `docs/estado.md` (4q), antes de la segunda sucursal (V1) |
| 4. «Público en general» sin origen, bitácora ni evento | Corregido (IT-157) | `M/Terceros/Terceros.Aplicacion/Terceros.cs:192-223`. Sin sesión queda con bitácora y sin evento |

## Pantallas

| Hallazgo | Estado | Evidencia |
|---|---|---|
| H1. Retiro de caja duplicado | Corregido (IT-156, IT-159) | `F/ventas/turno-dialogos.ts:66-69,237-260`; `F/ventas/turno-actual.ts:332-334` |
| H2. Ajuste o traspaso duplicado | Corregido (IT-162, IT-167, IT-174) | `F/inventarios/ajuste-formulario.ts:263`; `traspaso-formulario.ts:208`; `ajuste-formulario-envio.ts:99-105`. Resto: ver R2 |
| H3. Total de saldo a favor de otro cliente | Corregido (IT-162) | `F/credito/saldos-favor.ts:72,98-108`; `F/inventarios/lista-inv-resumen.ts:23-27` |
| H4. Total de valuación de otra fecha | Corregido (IT-162) | `F/inventarios/valuacion.ts:98,132-141` |
| H5. Fila con versión vieja | Corregido (IT-162) | `F/inventarios/reservas.ts` (`recargar` tras el error); `ubicaciones.ts:209-217` |
| H6. Reapertura de turno mostrada como error | Corregido (IT-164) | `F/ventas/turnos.ts:219-224` |

## Abiertos

| Abierto | Gravedad | Reserva mínima | Tamaño | ¿Programable sin decisión? |
|---|---|---|---|---|
| Aislamiento 2 (D-20) | Baja | `Parametros.cs`, prueba nueva en `P/Transversales`, SPEC-CORE-002 | S (compleja) | No: falta aprobar la enmienda; el texto está en la ficha B |
| Instalador A5 | Alta | `I/windows/instalar.ps1`, `I/pruebas/probar-windows.ps1`, SPEC-INS-001 | S a M (compleja) | No: la especificación no lo exige |
| Instalador M4, catálogos en el paquete | Media | `liberacion.yml`, `checklist-liberacion.md` | S | No: decidir de dónde sale el archivo de catálogos |
| Núcleo 3 | Baja (efecto en V1) | `Archivos.cs`, prueba nueva, SPEC-CORE-002 | S a M (compleja) | No: decidir si el archivo es de la sucursal o de la entidad |

## Restos anotados al corregir

| Resto | Gravedad | Reserva mínima | Tamaño | ¿Programable sin decisión? |
|---|---|---|---|---|
| R1. La bandeja de CORE deja aprobar una autorización que INV rechaza al consumirla (reporte de IT-142; el rechazo está en `Ajustes.cs:354-356`) | Baja | `M/Core/Core.Contratos`, `Autorizaciones.cs`, `M/Inventarios`, pruebas | M (compleja; toca contratos) | Sí, con plan técnico del coordinador |
| R2. Respuesta tardía de un envío descartado | Media | La de IT-182, reunida en IT-192 | S | Ya reservado y en curso; no asignar otra vez |
| R3. Prueba en Windows de un servicio que no arranca al actualizar (A3) | Baja | `I/pruebas/probar-windows.ps1` | S | Sí |
| R4. El flujo de liberación no exige `instalador` en verde y repite sus pasos de empaquetado (reporte de IT-187) | Baja | `.github/workflows/liberacion.yml`, `instalador.yml` | S | Sí |
| R5. Puerto y opciones de respaldo omitidos al actualizar (A6; reporte de IT-155) | Media | `I/linux`, `I/windows` | S | No: decidir si se conservan o se exigen |
| R6. Retención de la carpeta de respaldos previos (reporte de IT-168) | Baja | `I/**` | S | No: el dueño pone las cifras |

## Cobertura que las auditorías dejaron sin revisar

No son hallazgos y no se revisaron en este seguimiento. Se pueden encargar como auditorías de solo lectura: consultas de Terceros, Catálogo y Automotriz una por una; SQL de los reportes; sesiones y eventos de Sincronización; bitácora de Finanzas; contratos entre módulos; apertura por CSV, reposición y compra a fondo; cifrado y confianza de PC del instalador.
