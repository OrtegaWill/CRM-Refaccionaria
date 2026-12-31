# Cotejo de AC-CORE-01 a 11 y AC-SYN-01 a 03 contra las pruebas (IT-1223)

Acta interna de lectura: no es aceptación de Ortega ni del cliente. Hecha el 2026-12-28 sobre `main` `f93f1f763`. **No se corrió ninguna prueba**: se leyeron las aserciones. Escenarios: `refaccionarias-platform/docs/02-requirements/criterios-aceptacion.md` §1. Rutas de pruebas relativas a `refaccionarias-platform/src/backend/Pruebas/Integracion/`, salvo que se diga otra cosa.

**Veredicto.** **Cubierto** = hay una aserción concreta sobre cada «Entonces» y cada «Y». **Parcial** = falta alguno, o se prueba por otra vía. **Sin prueba** = ninguna.

**Resultado:** 14 escenarios; 11 cubiertos, 3 parciales (AC-CORE-07, 08 y 10), 0 sin prueba.

**Dónde corren.** Todas las pruebas .NET citadas son de integración (MySQL en contenedor) y **corren solo en Linux**: el trabajo de Windows de `.github/workflows/backend.yml:295-313` corre unitarias y de arquitectura, no integración. En un pull request corren los grupos que elige `docs/herramientas/grupos-ci.py`; la suite completa, cada día (`backend.yml:37-39`). Las pruebas de pantalla (`.spec.ts`) corren con `npm test` en `.github/workflows/frontend.yml:70`.

## 1. Matriz

| AC | Prueba y aserción de cada «Entonces» / «Y» | Corre en | Veredicto |
|---|---|---|---|
| CORE-01 No ver datos de otra sucursal | `Ventas/LecturasDeVentasAjenasPruebas.cs:291` (`BR_CORE_001_002_las_lecturas_de_ventas_no_muestran_nada_de`, variante `otra_sucursal`). **«responde que no existe»:** `:314` por cada venta ajena, con `:265-266` (404 `core.no_existe`, mismo cuerpo que un id inexistente). **«la bitácora no registra una consulta exitosa»:** `:361`, la foto de filas y `CHECKSUM` de todas las tablas, salvo `core_idempotencia` (`:196`), no cambia: tampoco `core_bitacora`. También `Ventas/ConfirmacionDeVentaPruebas.cs:278` (404) | Linux | **Cubierto**. Matiz del «Dado»: el usuario de la prueba tiene rol de empresa con sesión en una sucursal (`Core/ClienteHttpDePrueba.cs:113`); no se arma uno asignado solo a «Centro» |
| CORE-02 La sucursal sale de la sesión | `Ventas/CriteriosLiteralesE1Pruebas.cs` (`AC_CORE_02_…`). **«se registra en Centro o se rechaza»:** `:47` (201 o 4xx) y `:49-51` (documento, pago y movimiento en Centro). **«nunca en Norte»:** `:56` (cero filas en las tres tablas) | Linux | **Cubierto** |
| CORE-03 Otro usuario autoriza | `Ventas/CriteriosLiteralesE1Pruebas.cs` (`AC_CORE_03_…`). **«la línea queda con 10 %»:** `:101`. **«solicitante, autorizador, motivo, fecha y hora»:** `:105-112` (`ven_documento_linea_autorizacion` y `core_autorizacion` con las horas pedida y resuelta) | Linux | **Cubierto** |
| CORE-04 Nadie autoriza lo propio | `Transversales/AutorizacionesPruebas.cs:125` (`AC_IT021_5_nadie_autoriza_lo_que_solicito_…`). **«la rechaza e indica que se requiere otro autorizador»:** `:135` (422 `core.autorizacion.autoautorizacion_no_permitida`) y `:136` (sigue pendiente). Con parámetro apagado (el de fábrica). Sobre ventas reales, el mismo rechazo en `Ventas/AutorizarDevolucionDeAnticipoPruebas.cs:83` | Linux | **Cubierto**, por la API. La prueba del escenario usa un módulo de prueba, no una venta con descuento; la frase «pide a otra persona» es de la pantalla (ver §4) |
| CORE-05 Bitácora de la acción sensible | `Core/BitacoraDelCambioDePrecioPruebas.cs` (`AC_CORE_05_…`). **«usuario, terminal, fecha y hora, entidad, 100.00 y 120.00»:** `:29-42`. **«no existe operación para modificar o borrar»:** `Transversales/BitacoraPruebas.cs:177` (405 en la colección) y `:179` (404 o 405 por id) | Linux | **Cubierto** |
| CORE-06 Folios con ventas simultáneas | `Ventas/CriteriosLiteralesE1VolumenPruebas.cs` (`AC_CORE_06_…`, 50 ventas desde 5 PC activadas). **«50 folios distintos y consecutivos»:** `:41-43`, más `COUNT(DISTINCT)`, mínimo y máximo debajo | Linux | **Cubierto** |
| CORE-07 No habilitar sin dependencias | `Transversales/ModulosPruebas.cs:57` (`AC_IT021_3_no_se_deshabilita_…`). **«lo impide y lista las dependencias»:** `:78-79`, pero habilitando `pos` sin `ven`. De `tal` solo se asevera la lista declarada (`:43`: `ter`, `cat`, `ven`) | Linux | **Parcial**: el «Cuando» del escenario (habilitar el taller sin ventas) no se ejecuta en ninguna prueba |
| CORE-08 Deshabilitar no borra | `Taller/CierreTecnicoPruebas.DeshabilitarTaller.cs:16` (`PI_TAL_10_AC_CORE_08_…`). **«no se abren órdenes nuevas»:** `:49-52`. **«siguen visibles en la ficha del cliente»:** `:55-58`, por `GET /tal/ordenes?clienteId=`. **«los documentos de venta no cambian»:** `:72-75` | Linux | **Parcial**: la ficha del cliente sale de `GET /ter/terceros/{id}/historial` (pantalla `terceros/ficha-historial.ts`), y ninguna prueba con `tal` deshabilitado comprueba ahí la sección «Órdenes de servicio» con órdenes reales. `Terceros/HistorialConModuloApagadoPruebas.cs:31` prueba el mecanismo de solo lectura con secciones simuladas de `ven`, `fin` y `crm` |
| CORE-09 Historial de accesos | `Core/HistorialDeAccesosPruebas.cs` (`AC_CORE_09_…`). **«dos registros, el más reciente primero, con resultado, motivo, sucursal, terminal y hora»:** `:51` y el resto del bloque hasta `:65`. **«ni contraseña ni token»:** `:56` (lista exacta de campos) y `:66-68` | Linux (pantalla: `npm test`) | **Cubierto** |
| CORE-10 Tarea vencida, un solo aviso | `Crm/RecordatoriosPruebas.cs:31` (`AC_CRM_08_…`, dos vueltas el mismo día). **«un solo aviso en su bandeja»:** `:43` y `:46`. **«el contador de no leídos aumenta en uno»:** sin aserción. `Core/AvisosPruebas.cs:99,118` prueban la clave única sin mirar el contador | Linux | **Parcial** |
| CORE-11 Aviso a un rol | `Core/AvisosPruebas.cs:189,217,235` (`AC_CORE_11_…`). **«deja de contar para quien lo marca»:** `:250`. **«el otro lo sigue viendo no leído»:** `:251-253`. **«otra sucursal no lo ve»:** `:206` y la prueba de `:217` | Linux | **Cubierto** |
| SYN-01 Terminal no autorizada | `Sincronizacion/CriteriosLiteralesE1SincronizacionPruebas.cs` (`AC_SYN_01_BR_SYN_001_…`). **«lo rechaza por terminal no autorizada»:** `:37` (403 `core.sesion.dispositivo_no_autorizado` al entrar, calcular y vender) y `:41` (sin documento) | Linux (pantalla: `npm test`) | **Cubierto** |
| SYN-02 Código vencido y de un solo uso | `Sincronizacion/ActivacionPruebas.cs:83` (`AC_SYN_01_un_codigo_vencido_…`, prueba de SYN-02 con rótulo de SYN-01). **«se rechaza»:** `:106`, con el reloj en el límite de 15 minutos (`:92`), que cubre los 16 del escenario. **«un código ya usado tampoco»:** `:106` y `:128` | Linux | **Cubierto** |
| SYN-03 Enrolar sin internet | `Sincronizacion/ActivacionSinInternetPruebas.cs` (`AC_SYN_03_…`). **«la terminal queda activa»:** `:40` y la sesión de `:43`; `:44` cero salidas HTTP. No corta la red de la máquina: intercepta `HttpClient` y revisa referencias de red | Linux | **Cubierto** |

## 2. Huecos por gravedad

Ninguno alto: no hay escenario de seguridad, dinero ni inventario sin prueba.

1. **Media. AC-CORE-08, ficha del cliente.** Lo que se lee con el taller apagado es la lista del taller, no la ficha que ve el usuario.
2. **Baja. AC-CORE-07.** El rechazo está probado con otro par de módulos.
3. **Baja. AC-CORE-10.** Falta el contador.

## 3. Fichas propuestas (sin escribir)

- **CORE-08:** en `Taller/CierreTecnicoPruebas.DeshabilitarTaller.cs`, tras apagar `tal`, pedir `/ter/terceros/{id}/historial` y aseverar la sección «Órdenes de servicio» con la orden y `soloLectura`.
- **CORE-07:** en `Transversales/ModulosPruebas.cs`, con `ven` apagado, habilitar `tal` y aseverar 422 `core.modulo.dependencia_faltante` con detalle `ven`.
- **CORE-10:** en `Crm/RecordatoriosPruebas.cs`, leer el contador de avisos antes y después de las dos vueltas y aseverar +1.

## 4. Lo que se ve por la interfaz (aparte)

Ningún escenario de este bloque depende solo de la pantalla. Complementan a la API (rutas relativas a `refaccionarias-platform/src/frontend/aplicacion/src/app/`): `autorizacion/dialogo-autorizacion.spec.ts:197-203` (mensaje de autoautorización, CORE-04; asevera «No puedes autorizar tu propia solicitud»), `administracion/usuarios/usuario-accesos.spec.ts:75` (CORE-09), `avisos/avisos.spec.ts:65` (contador, CORE-10, con datos simulados) y `app.pc.spec.ts:38` (SYN-01). No se buscó un recorrido de navegador para estos escenarios.

## 5. Diferencias con documentos anteriores

- `docs/09-testing/matriz-trazabilidad.md` (tabla del 2026-12-05) da AC-CORE-07 por «Cubierto»; aquí es parcial por la regla de este cotejo. Su nota de AC-CORE-08 («falta lo del taller») ya no vale: la prueba de IT-582 lo cubre salvo la ficha del cliente.
- `COTEJO-CA-spec-syn-001-equipos-2026-12-28.md` (IT-1184) dice que las pruebas de integración de `Sincronizacion/` y `Core/` corren también en Windows al marcar el PR «listo». **No es así** según `backend.yml:295-313`: en Windows corren solo unitarias y de arquitectura. No se editó esa acta (fuera de la reserva).
