# Pendientes por módulo y plan de reparto (22-dic-2026, 19:00)

Sustituye en la práctica a `pendientes-conciliados-2026-12-15.md` y a `estado-por-modulo.md` (ambos atrasados). Parte de ese
informe, de los PR y fichas de hoy y de `docs/pendientes-por-construir.md`. **No está verificado contra el código ruta
por ruta**: cada pieza «A sin ficha» pasa primero por una lectura de verificación (§4, paso 0) antes de escribir su ficha.

Claves. **A** programable ya (especificación aprobada, sin dato ni decisión externa). **B** espera una decisión o un dato
de Ortega, del cliente o de un tercero. **C** depende de otra pieza. Estados: `PR nnn` en revisión o CI, `cola VPS` o
`cola OC` (OpenCode), `ficha` escrita sin lanzar, `sin ficha`.

## 1. Pendientes por módulo

| Id | Módulo | Pendiente | Tipo | Estado |
|---|---|---|---|---|
| P-01 | CORE/portal | Invitaciones: listar y cancelar (IT-804) | A | cola VPS |
| P-02 | CORE/portal | «Mis factores»: un factor sin confirmar no debe servir (IT-805) | A | cola VPS, tras P-01 |
| P-03 | CORE/portal | Acceso de soporte y auditoría | A/B | sin ficha ni especificación |
| P-04 | CORE/portal | Llave WebAuthn (biblioteca), recuperación y avisos por correo (proveedor), llaves raíz de licencias (N7) | B | espera decisión |
| P-05 | CORE | Autorización persistente del equipo (DEC-277) | B | propuesta `docs/propuestas/propuesta-autorizacion-persistente-del-equipo-2026-12-22.md` |
| P-06 | CORE/portal | Revisión de seguridad externa | B | tercero |
| P-07 | SYN | Rutas del portal de PCs: alta, renombre, reenvío, reactivar, historial (DEC-280/281) | hecho | IT-691 a IT-695 en `main` (verificado 2026-12-23) |
| P-08 | SYN | Cierres menores de emergencia: 409 en vez de 422 en `RespuestasApi`, selector de usuario de la credencial, 200 contra 403 en lista vacía | A (S) / B | 409: resuelto en la ruta, arreglo de fondo en IT-807; selector y lista vacía: B (verificado 2026-12-23) |
| P-09 | SYN | Filtro de `GET /sucursales` por permiso; página siguiente de `BajarCambios` (IT-617) | B / hecho | `BajarCambios` hecho (IT-625); el filtro sigue §6: decisión (verificado 2026-12-23) |
| P-10 | SYN | Abonos de más de 886 documentos: partir el evento por tramos | B | decisión de arquitectura |
| P-11 | SYN | Serie de emergencia, venta y cobro en modo central, conciliación (pasos 4 a 7 de SYN-005) | B/C | falta el prefijo de la serie |
| P-12 | SYN | Restauración IT-667 (aplicar lo que bajó); sucursal nueva `--unirse`; prueba de 72 h | B/C | IT-667 detenida por decisión de diseño |
| P-13 | SYN | Aplicador del central para AUT y REP (CRM ya está: IT-753, IT-783 en PR 640) | B | descartado el 2026-12-22; hallazgo: sus eventos caen en revisión `sinAplicador` (verificado 2026-12-23). **Decidido por Ortega (DEC-299): informativos, se pueden descartar; ficha IT-811** |
| P-14 | SYN | Instalador del central y despliegue | B | dominio y VPS (DEC-287) |
| P-15 | CAT | Rutas del portal de la política de precios (borrador y publicación) | hecho | IT-688, IT-701 a IT-703 e IT-712 en `main`, con pantallas (verificado 2026-12-23) |
| P-16 | CAT | Adoptar y unir altas urgentes en el portal (IT-802) | A | cola VPS |
| P-17 | CAT | Porcentajes de la política (DP-26) | B | dato del negocio |
| P-18 | CAT/TER | Unificar clientes con el mismo RFC (IT-657); tope de filas por parte en la línea base (IT-684) | hecho / B | tope hecho (IT-684); unificar por RFC: decisión (verificado 2026-12-23) |
| P-19 | TER | Fusión de terceros (IT-668) | B | diseño V1 |
| P-20 | TER | Edición de clasificaciones y tipos de unidad (IT-792) | A | PR 636 |
| P-21 | INV | Ajustes bajo concurrencia (IT-798) | A | PR 641 |
| P-22 | INV | PI-INV-04: movimiento del ajuste de cierre de traspaso (T7) | B | decisión abierta |
| P-23 | INV/CORE | Agregar `core` a las dependencias de INV (DEC-155); 4 llaves foráneas fuera de §8 | B | decisión de arquitectura |
| P-24 | COM | Cancelar o cerrar una compra y recibirla a la vez (IT-801) | A | VPS en curso |
| P-25 | VEN/POS/FIN | Caja y efectivo concurrentes (IT-786) | A | PR 623 con una prueba en rojo |
| P-26 | FIN | Gancho de prueba para cerrar M2 de IT-787 (orden de bloqueo proveedor→documentos) | A (S) | ficha IT-808 (sin gancho: fila retenida, como `OrdenDeBloqueosPruebas`) |
| P-27 | VEN | Unidad en el documento por origen del taller (alcance) | B | VEN-004 lo deja fuera |
| P-28 | FIS | Timbrado productivo y datos fiscales reales; bandera `fis` | B | solo Ortega |
| P-29 | TAL | Surtido bajo concurrencia (IT-797) | A | PR 639 |
| P-30 | TAL | Citas (OC-21), horas hábiles, atender sin presupuestar | B | datos del negocio |
| P-31 | TAL/pantallas | Ancho mínimo 960 (DEC-255) contra taller en tableta de 768 | B | decisión de Ortega |
| P-32 | AUT | Unidades pesadas (E2) | B | datos del cliente |
| P-33 | AUT | Activar y descartar la misma versión a la vez (IT-800) | A | cola OC |
| P-34 | CRM | Línea base y conciliación en el central (IT-783) | A | PR 640 |
| P-35 | REP | Indicadores de taller 7 y 8 (IT-803) | A | cola VPS |
| P-36 | REP | Indicadores de taller 3 a 6 (calendario) y 9; tablero ejecutivo, consolidado, comparativo | B/C | datos y definición; consolidado depende de P-13 |
| P-37 | Pantallas | Foco perdido al cerrar con Esc tras `releer` (cambio de propietario y listas con el mismo patrón) | A (S+S) | fichas IT-809 y IT-810 |
| P-38 | Pantallas | Pantallas de los módulos nuevos del portal (P-01, P-02, P-07, P-15, P-16) | C | tras sus rutas |
| P-39 | Pruebas | Las otras cinco aserciones de dos desenlaces en `ProspectosYEtapasConcurrentesPruebas.cs`; revisar la misma debilidad en las demás pruebas de concurrencia (IT-806 lo corrige solo en IT794_8) | A | sin ficha; tras PR 642; además IT801_3 (PR 645) exige `version_obsoleta` en la perdedora y no admite `reintentable` (bloqueo mutuo improbable pero posible); menores de IT-786 (PR 623): el caso 2 no comprueba la diferencia de 150 del corte si gana la reversa; si se agota la espera de `JuntasAsync` la compuerta no se libera; el caso 1 no comprueba qué turno devolvió el efectivo |
| P-40 | Servidor | Menores: `MensajeSeguro` con espacios y sinónimos (IT-799); ventana de mantenimiento de `cat/0008` | A | IT-799 en curso en OpenCode; lo otro es operativo |
| P-41 | Transversal | Demo de aceptación (G2), instalador nuevo, observaciones de la demo, purga IT-723 (DEC-292) | B | solo Ortega; no se regenera el instalador |

## 2. Decisiones que necesito de Ortega (con mi recomendación)

Hasta el 26-dic aplico mis recomendaciones salvo en lo que DEC-265 reserva a Ortega (producto o especificación, datos
reales, pagos, aceptación). Esto es lo que desbloquea más trabajo, ordenado por efecto:

| # | Decisión | Desbloquea | Recomendación |
|---|---|---|---|
| D1 | Cuántas cuentas de Windows por caja y si se usa Firefox (P-05) | La autorización persistente del equipo | Una cuenta por caja: certificado por equipo; puente local solo si el dato lo exige |
| D2 | PI-INV-04 / T7: movimiento del ajuste de cierre de traspaso (P-22) | Cierre de INV | Resolver con el contador; registrar el movimiento en el traspaso, no en el ajuste |
| D3 | Enmienda de §8 para las 4 llaves foráneas y `core` en INV (P-23) | Modelo lógico limpio | Admitirlas con enmienda explícita, porque ya existen y están probadas |
| D4 | DEC-255 contra el taller en tableta (P-31) | Pantallas de taller | Bajar el ancho mínimo solo en las rutas de taller en tableta |
| D5 | Partir el evento del abono (P-10) | Abonos de más de 886 documentos | Aceptar el límite: va a revisión con su motivo; poco probable en mostrador |
| D6 | Prefijo de la serie de emergencia y minutos sin latido (P-11) | Pasos 4 a 7 de SYN-005 | Dato tuyo; sin él no se programa |
| D7 | Alcance de unidad en el documento por origen del taller (P-27) | VEN-004 completo | Incluir el taller con el mismo formato (DEC-296) |
| D8 | Proveedor de correo, biblioteca WebAuthn, llaves raíz (P-04) | Recuperación de acceso del portal | Posponer hasta después del 26-dic |
| D9 | Diseño de IT-667 (restauración) y de la fusión de terceros (P-12, P-19) | Restauración y TER V1 | Sesión de diseño con Opus; sin urgencia |
| D10 | Demo de aceptación (G2), timbrado productivo y datos reales (P-28, P-41) | Aceptación | Tuyo; sigue en el orden que indiques |

## 3. Capacidad y carriles

Medición de hoy: carga 3–7, ~50 % de memoria libre en la Mac; tope por medición (carga ≤6–8 y ≥2 GB libres). Pruebas de
integración solo en GitHub (DEC-298), cuya cola está profunda (decenas de corridas por push): **el cuello de botella es la
CI, no los agentes**. Por eso conviene agrupar y no empujar sin necesidad.

| Carril | Quién | Hace | Capacidad |
|---|---|---|---|
| Servidor local | `programador-1` (Sonnet) | Fichas A de servidor con integración en GitHub | 1 a la vez; un segundo solo con reserva disjunta y carga baja |
| Pantallas local | `programador-2` (Sonnet/Haiku) | Pantallas y pruebas de teclado | 1 a la vez |
| VPS | Claude Code del VPS | Fichas de servidor de la cola `canal-vps` (funcionalidad nueva y concurrencia) | 1 serial, sin carga para la Mac |
| OpenCode | OpenCode | Fichas pequeñas de servidor y pruebas de la cola `canal-opencode` | 1 serial |
| Revisión | `revisor` Sonnet; Opus para seguridad, dinero y sincronización | Un revisor por PR, en cuanto se entrega | Según carga |
| Coordinador | esta sesión | Fichas, fusión con CI en verde, canales, decisiones | — |

Reglas que se mantienen: una ficha por programador, reservas disjuntas, rama y worktree propios, PR en borrador, nada
se fusiona sin Linux y Windows en verde y su revisión (DEC-170 para seguridad y dinero), ningún agente toca producción,
secretos ni el instalador.

## 4. Plan por olas

**Paso 0 (hoy, sin código): lectura de verificación.** Un agente de lectura comprueba en el código P-07, P-08, P-09, P-13,
P-15, P-18, P-26 y P-37 (existe o no, tamaño, archivos, choques con reservas y PR). De ahí sale la lista de fichas.

| Ola | Qué entra | VPS | OpenCode | Mac (programador-1 / -2) |
|---|---|---|---|---|
| **1 (en curso)** | Lo que ya tiene ficha y PR | IT-801 | IT-799 | IT-806 (PR 642) y cierre de IT-786 (PR 623); PR 636, 639, 640 y 641 a fusión |
| **2 (siguiente)** | Funcionalidad nueva de servidor | IT-802 → IT-803 → IT-804 → IT-805 | IT-800 y una ficha pequeña de A sin ficha (P-09 o P-18) | P-37 (pantallas, foco tras `releer`); P-26 (gancho FIN) |
| **3** | Portal de administración central | Ficha de P-07 (rutas de PCs) | Ficha de P-08 (cierres de emergencia) | P-15 (política de precios, en partes de tamaño M) y las pantallas P-38 en cuanto haya rutas |
| **4** | Cierre y consolidación | P-13 (aplicadores AUT y REP) | P-39 (endurecer pruebas de concurrencia) | P-36 consolidado (tras P-13), revisión de módulo y demo |

Criterios: nunca más de una ficha por carril; la siguiente ficha de cada carril debe estar escrita **antes** de que
termine la actual (colchón de 2); el coordinador repone la cola por los canales sin que Ortega lo pida. Una pieza B no se
programa: queda en la tabla de decisiones. Lo que Ortega apruebe del §2 pasa a A y entra en la ola siguiente.

## 5. Qué hago a continuación (sin esperar)

1. Lanzo el agente de lectura del paso 0 y, con su resultado, un planificador escribe las fichas de la ola 3 (la ola 2
   ya tiene fichas).
2. Marco listos y fusiono los PR de la ola 1 conforme pase la CI; reviso a los revisores por paquetes.
3. Mantengo los canales: ≥2 fichas en la cola del VPS y de OpenCode en todo momento.
4. Si OpenCode no da señal en más de una hora, aviso a Ortega y dejo de consultarlo.

## Verificación (2026-12-23)

Lectura del código de `origin/main` `db27156d5` (grep y lectura; no de la documentación). Reservas cotejadas con los PR abiertos
623, 636, 637, 639, 640, 641 y 642 (`gh pr diff --name-only`), con `docs/estado.md` y con IT-799 a IT-806.

- **P-07 hecho.** Rutas del portal en `Sincronizacion.Api`: alta y otro código (`RutasDeAltaDePcDelPortal.cs`), renombrar, reasignar y cajas, historial, suspender, revocar y reactivar (`RutasDePcsYOrdenesDelPortal.cs`), todas mapeadas en `RutasDelPortalDeSincronizacion.cs:41-45`; órdenes `altaPc`, `renombrarPc`, `reasignarPc` y `reactivarPc` en `CambiosYOrdenesEnElCentral.cs:54-57`; reenvío de PCs (`ReenvioDePcs.cs`); pruebas `Central/{AltaDePc*,RenombrarPc*,ReactivarPc*,HistorialDePc*,CajasDePcs*,ReenvioDePcs}Pruebas.cs`; pantallas `bibliotecas/portal/pantallas/{pcs-y-ordenes,historial-pc,dialogo-alta-pc,acciones-de-pc}.ts`. Sin ficha.
- **P-08 en parte.** (a) El 409 de `syn.emergencia.activa` y `sucursal_en_linea` ya sale bien: la única ruta que los produce (`RutasDeEmergenciaDelPortal.cs:151`) lo arregla a mano y el filtro de la sucursal tiene su propio 409 (`EmergenciaDeLaSucursal.cs:29`). Queda el arreglo de fondo en `RespuestasApi.EsConflicto` (S, A): **IT-807**. (b) El mensaje ya lleva el nombre releído (`emergencia.ts:935-942`); elegir al usuario de una lista necesita una ruta que ninguna especificación aprobada define (US-SYN-021 es propuesta): **B**. (c) 200 vacía contra 403: sigue atada a la duda N6 de SPEC-SYN-005 (`RutasDeEmergenciaDelPortal.cs:17`): **B**.
- **P-09 hecho en parte, el resto B.** La página siguiente de `BajarCambios` ya se sigue por `siguiente` (IT-625, `CambiosYOrdenesEnLaSucursal.cs:118-141`). `GET /portal/sucursales` filtra por `core.sucursal.administrar`, que es lo que fija SPEC-SYN-003 §6; los nombres para quien solo tiene `syn.estado.consultar` ya salen de `GET /sucursales/estado`. Cambiar qué permiso deja ver el nombre es una decisión de §6, no un arreglo (recomendación: que las pantallas tomen el nombre de `/sucursales/estado`). Sin ficha.
- **P-13 no construible (B).** Ya descartado el 2026-12-22 (`cola-de-trabajo.md`): aplicar AUT pide primero una enmienda de §7.3/§13 que defina sus filas. **Hallazgo nuevo:** la sucursal enlazada sigue publicando `aut.*` (`Automotriz.Aplicacion/Comun.cs:83`; rutas de escritura sin `.EscrituraDelCentral()`) y `rep.exportacion.*` (`Exportaciones.cs:94`), todo entra a `syn_bandeja_salida` y en el central no hay aplicador para ellos (`CatalogoDeAplicadores.Preparar` → revisión `sinAplicador`), y `TiposInformativos` está vacía, así que tampoco se pueden descartar. Decisión para el coordinador: un aplicador de acuse sin escritura, declararlos informativos, o no enviarlos.
- **P-15 hecho.** `GET|PUT /portal/cat/politicas-precio-sucursal` (`RutasDePoliticasDelPortal.cs`, IT-702), `GET /portal/cat/precios-sucursal` (`RutasDeLecturasDePreciosDelPortal.cs`, IT-703), borrador, diferencias con `politicas` (`DiferenciasDeCatalogo.cs:111`), publicar y restaurar (`RutasDeVersionesDelPortal.cs:46-51`); alta concurrente de políticas (IT-712); pantallas `politica-de-precios.ts`, `publicar-version.ts` y `versiones.ts`. Abierto, de Ortega: DP-26 e IT-737 (¿la primera publicación pasa por el umbral?). Sin ficha.
- **P-18 hecho en parte, el resto B.** El tope por parte de la línea base ya está (IT-684: `TopeDeParteDeLineaBase`, `LineaBaseEnElCentral.cs:59`), y el sufijo de `ter_tipo_unidad` tiene prueba (`LineaBaseDeTipoDeUnidadPruebas.cs`). El mismo RFC con otro id choca con `uq_ter_tercero_empresa_id_identificador_fiscal_clave` (`ter/0001`, línea 61) y rechaza todo el bloque; SPEC-SYN-002 §9.1 dice «se aceptan los dos y se marcan como posible duplicado», y eso exige cambiar esa llave única o mandar la fila a revisión: es decisión de diseño, junto con la fusión (P-19). Sin ficha.
- **P-26 A (S), solo pruebas, sin gancho en producción.** El orden proveedor→documentos está en `PagosProveedor.cs:169/185` (registrar) y `:335/353` (revertir), `SaldosFavorProveedor.cs:187-203` (aplicar) y `PorPagar.cs:172-173` (cancelar). `Pruebas/Integracion/Finanzas/OrdenDeBloqueosPruebas.cs` ya enseña la técnica determinista (fila retenida en otra conexión, espera `LOCK WAIT` y sonda `FOR UPDATE NOWAIT`, error 3572), con la que M2 sí muere: **IT-808**.
- **P-37 A (S+S).** `terceros/unidades.ts:362-366` abre el cambio de propietario con `releer: () => void this.cargar()` y `<ui-tabla [cargando]>` sin `[conservarFilas]`: al releer se quitan las filas y el botón que abrió el formulario desaparece (`teclado.spec.ts:353`, `focoRoto`). El remedio ya existe en `ui-tabla` (`conservarFilas`, `tabla.ts:120`) y lo usa `inventarios/lista-inv.ts:83`. El mismo patrón (`releer` + `<ui-tabla>` sin `conservarFilas`) aparece en `catalogo/{fuera-de-politica,politicas-sucursal,precios-sucursal}.ts` y `crm/{etapas,segmentos}.ts`: **IT-809** (terceros, el fallo comprobado) e **IT-810** (las otras cinco, primero se comprueba).

Reparto: IT-807 e IT-808 a OpenCode; IT-809 e IT-810 a `programador-2`. **Para el VPS no queda ninguna pieza A de servidor** entre estos ocho pendientes: su cola sigue con IT-802 a IT-805; lo siguiente para el VPS depende de las decisiones de P-13, P-18 y P-09.
