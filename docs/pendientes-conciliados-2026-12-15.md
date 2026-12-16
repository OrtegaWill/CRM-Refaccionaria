# Pendientes conciliados con el código (2026-12-15)

Sustituye en la práctica al inventario del 14-dic de `pendientes-por-construir.md` (que conserva el detalle de las revisiones). Lo hizo un agente de lectura contra `origin/main` y los PR 516 a 519; no corrió pruebas ni abrió el código de cada ruta. A = programable ya, B = decisión o dato de Ortega, C = depende de otra pieza, D = fuera de alcance.

Informe de pendientes (solo lectura, origen/main al 15-dic, PR abiertos 516 a 519). Verificado leyendo fichas, `git log`, `docs/estado-por-modulo.md` y archivos por nombre. No corrí pruebas ni abrí el código de cada ruta.
Claves: H=hecho, EC=en curso, P=pendiente. Letra A/B/C/D = clasificación. Tamaño S/M/L.
Dato general: `docs/estado-por-modulo.md` también está atrasado. Aún lista como abiertos los PR 481 y 482 y la IT-648. 519 (IT-666, línea base de FIS) está en borrador y no figura entre los PR que mencionaste.

VENTAS Y PRECIOS
- Consumos por unidad: H. IT-608/612/620/621; hay `ConsumosPorUnidad` en `ventas.servicio.ts` y `ter-cat/rutas.ts`.
- Factura consolidada: H. IT-613 en servidor y `fiscal/factura-consolidada.ts` en pantalla (IT-624).
- Detalle por unidad en el comprobante (DV2-18): P, B. Falta el dato del contador y el proveedor de timbrado.
- Unidad en el documento por origen (taller): P, B. Falta confirmar el alcance; VEN-004 lo deja fuera.
- Pantalla fuera de política: H. `catalogo/fuera-de-politica.ts` y su spec (IT-619 a 622/640, no verificado cuál).
- `origenPrecio` en `tal_orden_linea` y CopiaFirme: H. Existe `OrigenDelPrecioEnTallerPruebas.cs`; Taller usa origenPrecio en `PresupuestoComun` y `SustituirLinea`. No verifiqué qué IT lo entregó.
- Mostrar `origenPrecio` en venta y cotización: H. `venta-mostrador.ts:1724` y `cotizaciones.ts`.
- Consulta previa del rango (IT-600 D2): P, pero opcional. Sin ficha ni especificación, por eso no es A.
- Rutas del portal para la política de precios y borrador con publicación: P, C. Depende del flujo del portal; en `Sincronizacion.Api` no hay rutas de política o publicación. No verificado a fondo.
- Porcentajes de la política (DP-26): P, B. Es un dato del negocio.

LICENCIAS (SYN-004)
- Pantalla «Licencia» y franja de aviso: H. IT-599 y IT-627/630.
- Topes en altas, `ILicencias`, CP-SYN-110: EC. PR 516 (IT-685, borrador). Sus menores siguen abiertos (reposición con `pcs` vencido, LEEME de CORE con la firma vieja, prueba de `ReactivarUsuario`).
- Entrega por latido (paso 7): P, C. Necesita la emisión; la convención de revocación por latido no está fijada (IT-685).
- Emisión, plantillas y revocación en el portal: P, B. Las llaves raíz son decisión N7 de Ortega. No hay ruta de emisión en el código.
- Llaves raíz reales: P, B (N7). La copia en disco de §10 (`CopiaDeLicencia.cs`) existe, así que esa parte está H.

EMERGENCIA (SYN-005)
- Trabajador de servicio (paso 1, T-01): H. IT-615 (commit 6afa2604c).
- IT-597 (suspender venta): H. Ficha IT-597; `estado-por-modulo` la da por integrada.
- IT-609 y IT-610: H. Con IT-626 y IT-643; IT-681 se cerró como duplicado de IT-626.
- Rutas de sesión en el central (IT-650): H por ficha; sus riesgos siguen listados (`dispositivoId` no secreto). No verifiqué que esté fusionada.
- Rutas del portal, lectura y credenciales (IT-679a): H. PR 509.
- Rutas del portal para abrir y pedir cierre: EC. PR 517 (IT-679b).
- Pantalla «Emergencia» del portal: EC. PR 518 (IT-679c). Depende de 517 y 509.
- Serie de emergencia (paso 4, DV2-05): P, B. Falta el prefijo; no hay código de `SerieDeEmergencia`.
- Venta, cobro y turno en modo central (paso 5): P, C. Necesita la serie y el prefijo. IT-683 solo enmendó la especificación (`reanudarVenta`, DEC-278).
- Conciliación y `syn_emergencia_paso` (6 y 7): P, C. Existe `TareaDeConciliacionDeEmergencia.cs`; el alcance real no está verificado. Depende del paso 5.
- Minutos sin latido y plazo de factura (DV2-04 y 08): P, B. Datos del negocio.
- Prueba de posesión del `dispositivoId`, y quién conoce la contraseña de emergencia (D4): P, B. Confirmar con Ortega.
- Alta de credencial a mano por GUID y arreglo del «de el» (IT-679c): P, A, S. Choca con 518.
- 422 en lugar de 409 en `RespuestasApi`: P, A, S. Archivo compartido, ficha aparte.
- Pendientes de IT-683 (`cerrada_por`, DROP CHECK + ADD en una sola transacción): P, C. Van con 517.

PORTAL (SYN-003)
- Aplicación web, sesión al recargar, archivos servidos por el central: H. IT-616, 635, 644/645, 646.
- Estado de sucursales con nombres: H. IT-651/652 y `estado-de-sucursales.ts`. Falta una ficha de servidor para el filtro de `GET /sucursales` por permiso.
- Reportes consolidados (`rep_resumen_diario`): P, C. «Tableros consolidados del central» sigue pendiente en REP. Depende de que el central aplique eventos.
- Borrador, publicación y bandeja de altas urgentes: P, C. Existen `RevisionDeAltasUrgentes.cs` y la cola de revisión en `revisiones.ts` (IT-654/665). La publicación de precios no la encontré.
- PCs y órdenes: H. IT-656 y 678 (`pcs-y-ordenes.ts`). Siguen faltando rutas para alta, renombre, reenvío y reactivar PC.
- Existencia en red: H. IT-617.
- Acceso de soporte y auditoría: P, A (no seguro). `estado-por-modulo` lo marca pendiente y no hay ficha; faltaría especificación.
- Llave de acceso WebAuthn: P. Solo aparece en `portal/LEEME.md`. Puede ser A, pero necesita aprobar la biblioteca (B por decisión técnica). M.
- Recuperación de acceso y avisos por correo: P, B. Falta el proveedor de correo (T3).
- Revisión de seguridad externa: P, D. Es una persona externa.
- Accesibilidad del portal: H. IT-669. Lo que queda es menor.

SINCRONIZACIÓN (SYN-002)
- Flujo de cambios §8.8: EC, parcial. Existencia en red (IT-617/625) y terceros hacia las sucursales (IT-668, PR 515, fusionado) están H. Los demás módulos están P. La página siguiente de `BajarCambios` (IT-617) sigue P, S.
- El central aplica eventos: H para Caja (IT-653), Taller (IT-661 en PR 510), FIN, COM y TER (IT-657 a 659), y FIS (IT-664, PR 514). Siguen sin aplicador CRM, AUT y REP.
- Líneas base: H para Caja (IT-655), FIN (IT-660), COM (IT-662) y TAL (IT-663, PR 513). FIS es EC (PR 519).
- Restauración con época §8.9: H en parte. IT-618 (época) y IT-643/649 (bajar y guardar) están hechas. IT-667 (aplicar lo que bajó) quedó detenida y espera una decisión de diseño: B (dueño del diseño).
- Sucursal nueva §8.7 (`--unirse`): P, C. No hay código de `unirse`; necesita el instalador.
- Prueba de 72 horas y de carga: P, C. Necesita un equipo y lo anterior.
- Instalador del central: P, B. No hay central desplegado (DEC-138); G2 en espera de la demo de Ortega.
- Unificación de clientes con el mismo RFC (IT-657), menores de IT-658, tope de filas de la línea base (IT-684): P, A, S a M. Tocan Sincronización, TER y FIN.

OTROS
- TAL: mover el mensaje de reingreso a `surtido.mensajes.ts`: H. La IT-648 (mensaje de reingreso) está fusionada, no verificado el detalle. Atender una recomendación sin presupuestarla: P, B (negocio).
- Correcciones de especificación por SC (IT-598, 603, 608): P, B (coordinador).
- Seguridad de rutas: H en IT-674 a 677. Sigue P agregar `core` a las dependencias de INV (DEC-155), para las 4 rutas de almacenes y ubicaciones y para `pos/cajas`: B (decisión de arquitectura).
- Fusión de terceros (IT-668): P, B (diseño de TER, hoy V1).
- Unidades pesadas AUT (E2), timbrado productivo (FIS) y citas (OC-21): P, B (datos de Ortega o del cliente).
- Tienda en línea y nómina: D. No aparecen en el archivo; no hay ítem por clasificar.

CANDIDATOS (A), EN ORDEN
1. Rutas del portal de PCs que faltan (alta, renombre, reenvío, reactivar; IT-656/678). Tamaño M. Módulo SYN y portal. Archivos: `Sincronizacion.Api/RutasDePcsYOrdenesDelPortal.cs`, `portal/pantallas/pcs-y-ordenes.ts`. Sin choque con 516 a 518, salvo que 518 toque el mismo marco del portal.
2. Rutas del portal para política de precios (borrador y publicación). Tamaño L. Módulo CAT y SYN. Archivos probables: `Catalogo.Api/RutasDePreciosDeSucursal.cs`, `Sincronizacion/VersionesEnElCentral.cs`. No choca; es la mayor brecha de administración central. Verifiqué que falta, pero no que tenga especificación aprobada, así que puede ser C.
3. Soporte y auditoría en el portal. Tamaño M. Módulo SYN y CORE. Hoy solo hay una línea en `estado-por-modulo`. Necesita especificación; puede ser B.
4. Pendientes de calidad de la central: unificación de clientes duplicados por RFC (IT-657), tope de filas por parte en la línea base, y la página siguiente de `BajarCambios`. Tamaño S cada uno. Módulo SYN y TER. Choca con 519 (Sincronización/Central) si tocan los mismos cargadores de línea base.
5. Cierres menores de emergencia: 409 en lugar de 422 en `RespuestasApi`, selector de usuario para la credencial, ruta del permiso en la lista vacía (200 contra 403). Tamaño S. Choca con 517 y 518 hasta que se fusionen; hay que esperar.
No verificado: el tamaño y el choque exacto de archivos de las ramas 516 a 519 (leí solo las carpetas de sus cambios), la existencia de especificación aprobada para 2 y 3, y el estado de IT-650 y 661 en main.
