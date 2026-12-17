# Pendientes por construir (inventario del 14-dic)

> Desactualizado en varios ítems: la conciliación vigente con el código es `docs/pendientes-conciliados-2026-12-15.md`.


**Ventas y precios**
- Pantalla de consumos por unidad: PR 438.
- Pantalla de factura consolidada: IT-613.
- Detalle por unidad en el comprobante (DV2-18): contador y proveedor de timbrado.
- Unidad en el documento por origen (taller): sin bloqueo técnico; VEN-004 deja el taller fuera, conviene confirmar el alcance.
- Pantalla «fuera de política»: PR 437.
- `origenPrecio` en `tal_orden_linea` y `CopiaFirme`: sin bloqueo (servidor, TAL y VEN).
- Mostrar `origenPrecio` en venta y cotización: sin bloqueo; ninguna SPEC exige la pantalla.
- Consulta previa del rango para el gerente (IT-600 D2): opcional.
- Rutas del portal para la política de precios (una sucursal enlazada no puede cambiarla): IT-614 y el borrador con publicación.
- Porcentajes de la política (DP-26): dato del negocio.

**Licencias (SYN-004)**
- Pantalla «Licencia» y franja de aviso (IT-599 B): PR 435.
- Topes en altas, `ILicencias` y CP-SYN-110: PR 435.
- Entrega por latido (paso 7): PR 435 y la emisión.
- Emisión, plantillas y revocación en el portal (paso 6): IT-614, PR 435 y llaves raíz.
- Llaves raíz reales y copia en disco de §10: decisión N7 de Ortega para las llaves; la copia, PR 435.

**Emergencia (SYN-005)**
- Trabajador de servicio (paso 1, T-01): sin bloqueo; buen candidato siguiente.
- IT-597: PR 435 y falta abrir su PR.
- IT-609 (PCs, credencial y sesión) e IT-610 (guardias): IT-597.
- Rutas del portal para abrir y cerrar, con segundo factor: IT-597 e IT-614.
- Serie de emergencia (paso 4): prefijo pendiente de dato; no lo verifiqué contra el código de series.
- Venta, cobro y turno en modo central (paso 5): IT-609, IT-610 y la serie.
- Conciliación y `syn_emergencia_paso` (pasos 6 y 7): paso 5.
- Pantallas de emergencia: las rutas anteriores.
- Minutos sin latido y plazo de factura (DV2-04 y 08): datos del negocio.

**Portal (SYN-003)**
- Aplicación web del portal (aceptar invitación, entrar, segundo factor, sesiones, códigos): sin bloqueo, las rutas ya están en `main`; la cookie `__Host-` exige HTTPS en desarrollo y falta resolver cómo conservar la marca al recargar.
- Estado de sucursales: IT-614.
- Tableros y reportes consolidados (`rep_resumen_diario`): IT-614.
- Borrador, publicación y bandeja de altas urgentes: IT-614.
- Órdenes, PCs y cola de revisión por rutas: IT-614.
- Existencia en red: IT-614 y el flujo de cambios.
- Acceso de soporte y auditoría: IT-614.
- Llave de acceso WebAuthn: sin bloqueo técnico; puede requerir aprobar una biblioteca.
- Recuperación de acceso y avisos por correo: proveedor de correo (T3).
- Revisión de seguridad externa: persona externa, antes de abrir a un cliente.

**Sincronización (SYN-002)**
- Flujo de cambios §8.8 (ningún módulo produce ni aplica aún): sin bloqueo; candidato servidor.
- Restauración con época y recuperación §8.9: no encontré construcción; sin bloqueo.
- Sucursal nueva §8.7 (`--unirse`): no encontré construcción; necesita el instalador.
- Prueba de 72 horas y de carga: lo anterior y un equipo.
- Instalador del central (dos llaves, proxies, dos cuentas MySQL): no hay central desplegado (DEC-138).

**Otros**
- TAL (IT-602): atender una recomendación no la presupuesta (decisión del negocio); mover el mensaje de reingreso a `surtido.mensajes.ts` (menor, sin bloqueo).
- Correcciones de especificación por SC (IT-598 D1 y D6, IT-603 D2, IT-608 D1 y D6): coordinador.
- El roadmap no se actualiza con el avance y no aportó pendientes nuevos.

- SYN §8.8 (IT-617): tras un corte por tamaño, `BajarCambios` no pide la página siguiente hasta el próximo latido (solo lo hace si llegó llena). Sin bloqueo.

**Emergencia, riesgos de la revisión de IT-609 (antes de abrir rutas de emergencia)**
- La sesión de emergencia se ata a un `dispositivoId` que envía el cliente y no es secreto: la ficha de rutas debe exigir prueba de posesión o aceptar el riesgo de forma explícita.
- Quien da de alta la credencial de emergencia conoce la contraseña (D4): lo confirma Ortega.

- Conteo con el contador global `Com_select`: solo faltaba Taller/SeguridadYVolumen (IT-632). PreciosPorLote cuenta en proceso y BandejaAlFinal no cuenta consultas: no requieren cambio.

- IT-635 montó la web del portal (solo desarrollo, puerto del central 5090). Falta: que el central sirva los archivos, conservar la marca al recargar y prohibir en eslint que el portal importe la sesión de la sucursal por ruta relativa.

- Tras IT-609 (PR 453): al desplegar, actualizar el central antes que las sucursales (un central anterior rechaza la línea base con «syn»). Una sucursal que ya envió su línea base no manda sus PCs activas hasta que se suspendan o revoquen y reactiven (D3): para usar emergencia en ellas hará falta una ficha de reenvío de PCs.
- Portal (IT-651): GET /sucursales filtra por core.sucursal.administrar; quien solo tenga syn.estado.consultar ve «Sucursal <id>» sin nombre. Falta ficha de servidor.
- El central no aplica eventos de TER, FIN, COM, TAL, CRM, AUT, FIS ni REP: la operación completa queda en revisión sinAplicador (venta a crédito, abono, recepción, taller, alta de cliente). Fichas IT-657 a 659 (TER, FIN, COM); faltan TAL, líneas base de FIN/COM/TAL y el resto. No afecta a una sucursal sola ni hay central desplegado (DEC-138).
- Central (IT-657): el mismo cliente (mismo RFC, otro id) capturado en dos sucursales hace rechazar el bloque de línea base de la segunda (LineaBaseDeTerceros). Hace falta ficha de unificación o carga en revisión. Ídem revisar ter_tipo_unidad (sufijo sin prueba propia).
- Portal (IT-656): syn.dispositivo.administrar exige alcance de empresa (DEC-099), pero SPEC-SYN-003 §4 dice que el gerente suspende PCs de su sucursal. Se dejó el alcance de empresa.
- Central (IT-658), menores de revisión: una sucursal con versión mayor puede reescribir la línea de crédito que el central conserva (contra «gana el central» cuando el central la edite); credito.bloqueado de la segunda sucursal se pierde; referencias entre tablas FIN no comprueban sucursal; sin tope de tamaño para `filas`.
- Central (IT-659 / DEC-274): línea base de Compras con producto-proveedor y relleno de producto_proveedor_id nulos.
- Recuperación de sucursal (IT-667, detenida antes de programar): (1) los aplicadores de VEN, INV, POS y CAT copian con pérdida (VEN deja nulos observaciones, precio_manual y descuento_regla_id y la huella en ceros; INV escribe la copia del receptor), buenos para el central pero no para restaurar al dueño del dato; (2) CORE, TER, COM, FIN, CRM, FIS, AUT, TAL y SYN no tienen aplicador en la sucursal; (3) `IFolios` solo tiene `SiguienteAsync`, falta avanzar la serie al máximo recuperado. Decisión pendiente (diseño): restaurar con eventos de copia completa (`filas`) o desde respaldo y usar el central solo para el hueco. Lo bajado (IT-649) queda guardado; no se pierde nada.
- Terceros (IT-668): la fusión de terceros (apuntar el id anterior al vigente) no existe en TER (SPEC-TER-001 la deja a V1; pide migración y decisión de modelo); el flujo de cambios deja el rastro de una edición local conservada solo en bitácora porque la sucursal no tiene cola de revisión.
- Accesibilidad (IT-669): la guarda `portal-accesibilidad` solo ve input/select crudos; los campos de `ui-campo` quedan cubiertos solo por los specs de foco. Los aria-label de listas son textos nuevos mínimos aceptados por el coordinador.
- Seguridad de rutas (IT-674): 22 escrituras de la sucursal declaran solo `.ConSesion()` y comprueban el permiso en el caso de uso (muestreo de 3 correcto: INV almacenes, POS cajas, TER contactos). Pendiente: declarar el permiso concreto en la ruta (CORE autorizaciones aprobar/rechazar y archivos; TER roles, contactos y direcciones; INV almacenes, ubicaciones y cerrar traspaso; VEN precios/calcular y reglas de descuento; POS cajas y ventas en espera). La prueba las lista y falla si aparece otra. En el central solo se prueba el primer método de cada ruta.
- Portal, sesión de emergencia (IT-679, sin ficha): las rutas de IT-650 son de la PC de la sucursal (firma del dispositivo) y no sirven a una pantalla del portal. Faltan rutas del portal para abrir, cerrar y consultar la emergencia y administrar la credencial (US-SYN-021, solo propuesta), con segundo factor reciente; después, una pantalla «Emergencia». Portal, PC y órdenes: sin ruta para reenviar, reactivar, alta ni renombrar PC; suspender o revocar una PC ya revocada se emite igual (duda abierta de IT-656).
- Seguridad de rutas (IT-675, IT-676): las rutas con permiso dinámico («uno u otro» o según el dato) quedan en `ToleradasPorDiseno` de CoberturaDeSeguridadDeRutasPruebas con su motivo. Las 4 rutas de almacenes y ubicaciones de INV usan `core.sucursal.administrar` y no se pueden declarar en la ruta porque INV no declara dependencia con core (DEC-155): decisión de arquitectura pendiente (agregar `core` a las dependencias declaradas de INV; igual con `pos/cajas`).
- Tope de filas del central (IT-680): un abono aplicado a ~1,300 documentos o más superaría 1 MiB y quedaría en revisión sin salida (estimado, no medido; poco probable en mostrador). La línea base (LineaBaseEnElCentral y cargadores de VEN, POS e INV) no tiene tope de filas por parte, solo el PUT de 64 MB: ficha aparte si se quiere.
- Lista de emergencias del portal (IT-679a): sin el permiso devuelve 200 vacía; `/ordenes` responde 403 cuando hay sucursales visibles sin permiso. Incongruencia menor; se decide con N6 en la enmienda de SPEC-SYN-005.
- IT-679a: «bitácora con usuario nulo» sobrevive como mutación equivalente (el filtro del portal ya pone el usuario).
- IT-683 (menores de la revisión): IT-679b debe llenar `cerrada_por` al pedir el cierre (la orden `reanudarVenta` se firma con `cerrada_por` o, si es nulo, `abierta_por`); el paso 5 puede chocar con el latido (1213) y se reintenta en la vuelta siguiente, sin reintento inmediato; en `syn/0022` el `DROP CHECK` y el `ADD` van en sentencias separadas (si falla la segunda, la tabla queda sin CHECK); `EstadoVisible` del portal usa el literal 'reanudarVenta' y no tiene prueba propia; que el paso 5 sea una sola transacción solo lo descarta la lectura del código, no una prueba. Faltan los pasos 5 y 6 de SPEC-SYN-005 §11 (venta de emergencia en el central) y el prefijo de la serie (DV2-05).
- IT-685 (menores del ciclo 2): la revocación por fraude (§9.6) se reconoce porque los derechos ya habían terminado su gracia al emitirse la licencia (`EmitidoVencido`); una licencia normal reemitida que copie un derecho `pcs` ya vencido se leería como revocada y no repondría (choca con §4 punto 4). Una revocación que llegue por latido (paso 7) no se detecta: fijar la convención al construir la emisión en el portal. Falta una prueba de `ReactivarUsuario` con tope `usuarios` a nivel de sucursal y de empresa (solo hay de organización). El LEEME de CORE muestra la firma vieja de `PuedeAgregarAsync` (sin `repone`). Con `pcs` vencido, una sola PC revocada permite reponer hasta la suma (sin historial de repuestas, DEC-279).
- `RespuestasApi` (Compartido/Rutas) responde 422 a `syn.emergencia.activa` y `sucursal_en_linea`, que la especificación define como 409; IT-679b lo resuelve a mano en la ruta de abrir. Arreglo de fondo en un archivo compartido: ficha aparte.
- IT-679c (menores de la revisión): el alta de una credencial de emergencia a otro usuario pide su identificador a mano (el portal no tiene lista de usuarios); un id válido mal copiado da de alta a otra persona sin aviso, y el mensaje de éxito no lleva el nombre («…de el usuario», con el error «de el»). Arreglo: ruta para elegir al usuario o mostrar el `nombreAcceso` de la relectura. Un texto que no es GUID responde un 404 de enrutamiento y se muestra «El portal no pudo responder». Falta prueba de «lectura vieja» para la lista de credenciales. `transicion_invalida` puede salir como 422 (ErrorDeRegla) y no como 409; la pantalla decide por código.
- IT-686 (menores de la revisión): tras revocar y rehabilitar un enlace, los cambios de traspaso del intervalo no se registran (D2) y luego llega un `cancelada`/`cerrado` sin su `registrada`/`enviado`: la sucursal responde `Falta` siempre y detiene el flujo (también existencia y terceros). Hace falta que la sucursal pida de nuevo el traspaso o documentar la intervención. `sucursalEmisoraId` falta en `catalogo-api.md`. La versión de los cambios de traspaso sale de `CargasDeEventosDeRed.Version` y `Versiones` solo lista la de existencia (hoy ambas 1). No se probó el paso por `GET /cambios` con dos bases.
- IT-687 (menores de la revisión): D2 se corrige en la ficha: la bandeja de altas urgentes exige `syn.revision.resolver` con alcance de empresa (DEC-099), así que un rol solo de sucursal recibe 403; si se quiere que el gerente de sucursal vea la bandeja de la suya, hace falta un permiso de consulta de sucursal en otra ficha (decisión de producto). Para la ficha de adoptar/unir: agrupar precio y choques con `IN (...)` (una página de 200 hace unas 401 consultas); quitar solo `c.empresa_id` de `Alcance` probablemente no lo detecta la prueba (defensa adicional).
- IT-697 (menores de la revisión): las mutaciones 1 (código en storage) y 8 (Esc borra la señal) están débiles en las pruebas: la 1 mira solo DialogoAltaPc, no el servicio ni la pantalla; la 8 solo el DOM, no la señal. `POST /pcs/{id}/codigo` va sin Idempotency-Key (repetir a mano tras una caída puede generar otro código). La hora del aviso previo es lectura + 15 min y no se recalcula. Al fusionar con IT-696 (PR 524): unir los dos lados de pcs-y-ordenes.ts, su spec (`conSucursal(pcs, lista, altas, cajas)`) y LEEME; conservar `void cargarAltas` y el `Promise.all` con cajas.
- IT-688 (menores de la revisión): la huella cubre el costo (E3): quien no tiene `cat.costo.consultar` puede notar que algo cambió sin ver el valor (decisión de negocio si se quiere excluir). El bucle de sucursales visibles de `RutasDeVersionesDelPortal` no se usa en la práctica (permisos de alcance de empresa, DEC-099). Faltan pruebas de la proporción sin base y de los márgenes sin permiso.
- IT-691 (menores de la revisión): `OrdenarSobrePc.CancelarAsync` (PcsYOrdenesDelPortal.cs) duplica a `CancelarOrden.CancelarAsync` y nadie la llama: quitarla en IT-692. `porEnlazar` sigue emitiendo órdenes (SYN-003 §6 dice «409 si el enlace no está activo»; decisión del coordinador). El 403 de reactivar no tiene prueba propia (comparte UbicarAsync con suspender).
- IT-708 (menores de la revisión): con el envío congelado, las listas de lista y categoría del alta no se deshabilitan (si el usuario cambia la lista, el reintento manda la anterior): agregar `[disabled]="congelado() !== null"`. `elegirEmpresa` no limpia `soloLectura` (un 403 en una empresa deja en solo lectura a las demás; es el lado seguro). El selector de sucursales usa `GET /sucursales`: sin ese permiso, la lista sale vacía.
- IT-690 (seguimiento de la revisión): `Autorizaciones.cs:618` escribe un rechazo con sucursal que no viaja al central; ficha de seguimiento: pasar `_accesos` en esa línea y volver OBLIGATORIO el parámetro `accesos` de `PoliticaDeAcceso` (hoy opcional: un caso de uso nuevo lo omitiría sin aviso). El rechazo se atribuye a la PC antes de verificar su firma: quien conozca el id puede generar a lo más `RechazosPorVentana` filas por ventana a nombre de esa PC (contador en memoria, por proceso): tenerlo en cuenta en IT-695. Falta anotar el evento `core.sesion.registrada` en `catalogo-api.md`.
- IT-702 (seguimiento de la revisión): (1) al fusionar el PR 526 (IT-688) falta una aserción de que la política aparece en `/portal/syn/versiones/diferencias`; (2) ninguna prueba de políticas hace un alta concurrente (la unicidad la protege, pero sin prueba); (3) línea en `Modulos/Catalogo/LEEME.md` sobre las rutas del portal.
- IT-703 (menores de la revisión): documentar las tres rutas de lectura en `Modulos/Catalogo/LEEME.md` y `catalogo-api.md`; sin `empresaId` se toma la única empresa de la sesión (decisión del coordinador, DEC-265, vale para IT-702 e IT-703); ninguna prueba detecta quitar solo el filtro de empresa en `ListarAsync` (no filtra nada porque la sucursal ya amarra la empresa).
- IT-693 (menores de la revisión): `codigo_repetido` y `transicion_invalida` del lado de la sucursal no tienen prueba propia; `INSERT IGNORE` en `syn_alta_de_pc_clave` también traga errores de llave foránea (`AltaDePcDelPortal.cs:228`): distinguir llave repetida de otro error; desfase de reloj real entre central y sucursal frente a los 15 minutos sin verificar.
- IT-692 (menores de la revisión): faltan pruebas específicas de 403 sin permiso, 409 por enlace suspendido y cuerpo mayor a 1 KB en `POST /pcs/{id}/renombrar` (el código los cubre; `PortalAlcancePruebas` solo agrega el 404 ajeno). Errores: nombre repetido = 422 `syn.dispositivo.nombre_repetido` (así lo dice la ficha).
- IT-698 (por cerrar): los textos de tipos de orden y estados del historial (`suspenderPc`, `revocarPc`, `reactivarPc`, `pendiente`, `entregada`, `ejecutada`, `cancelada`, `vencida`, `fallida`) son suposición del programador; confirmarlos contra IT-695 al fusionar. La hora de los rechazos usa la zona del navegador. El PR de IT-698 choca en `pcs-y-ordenes.ts`, su `.spec.ts` y `LEEME.md` con los PR 524 y 525: fusionarlo después de ambos.
- IT-694 (menores de la revisión): falta prueba de 403 propia en `GET /sucursales/{id}/cajas` y `POST /pcs/{id}/reasignar` (usan el mismo alcance que `/pcs`); D2: `RegistroDeCambios` no se tocó (bitácora con `EscritorDeBitacora`, sin usuario; `solicitadaPor` en los valores): evaluar si debe llevar usuario del portal.
- IT-707 (por cerrar): si una restauración falla (422) el panel se cierra y se pierde la nota; no hay prueba de la conexión en `versiones.spec.ts`.
- IT-701 (menores de la revisión): ninguna prueba ejerce el tope de 8 KB del cuerpo de publicar/restaurar; la pantalla (IT-707) debe decir «ya estaba publicada» con 200 (ya lo hace); los faltantes se revisan antes que la huella (la ficha decía lo contrario; E5 no fija el orden). Lección: cada programador usa su propia carpeta de borradores para mutaciones (la compartida `scratchpad/mut` fue sobrescrita por otro agente).
- IT-709 (por construir): visibilidad en el riel de `cascaron/secciones.ts`: un usuario con solo `syn.version.confirmar` puede no ver la sección Administración; ficha pequeña (frontend, archivo del cascarón). Tampoco hay LEEME de pantallas de la aplicación actualizado. Los campos `proporcionPct`, `preciosQueCambian`, `preciosComparados` y `enEsperaDesde` del servidor son nulables (la pantalla muestra «Sin dato»).
- IT-709 (menor de la revisión): no hay spec de 409 para «rechazar», solo para «confirmar» (comparten la ruta `alTerminar`).
- IT-704 (menores de la revisión): la excepción de `syn.version.confirmar` en `Arquitectura/RolesDeOrigenPruebas.cs:164` deja libre el permiso para cualquier rol (la de integración sí lo limita al Gerente): acotarla; la respuesta 422 de confirmar devuelve `ex.Message` en el catch de `ConfirmarAsync`: devolver texto propio, no el mensaje de la excepción; `VersionEnEsperaPruebas` y `SincronizacionDeCorePruebas` sin repetir tras el último merge (disco lleno): la CI las corre.
- IT-695 (menores de la revisión): sin caso 403 propio de `/portal/pcs/{id}/historial` (depende del helper compartido de IT-691); la consulta de órdenes filtra por `JSON_EXTRACT` sin índice (`HistorialDePc.cs:86`): medir con volumen y, si hace falta, columna generada con índice; un rechazo que llegue a una hora ya publicada (reloj que retrocede) se pierde sin aviso (`RechazosDePc.cs:40`): decidir si se registra o se acumula en la hora siguiente. Retención del historial (O3) sin purga hasta que Ortega fije periodo.
- IT-705 (menor de la revisión): el tope de 20 versiones en espera por latido, del lado de la sucursal, no tiene prueba propia (en la práctica hay una espera por ámbito).

- **IT-713 (revisión Opus, PASA):** (1) `registrar-respaldo --resultado correcto` confía en quien lo llama: el guion de respaldo (IT-717) debe llamarlo SOLO tras descifrar y verificar el respaldo en el destino, y debe incluir una prueba de que un respaldo fallido no lo invoca. (2) Falta una prueba de la instantánea vacía (sale 0, «0 avanzaron»). (3) Una excepción que no sea de MySQL ni `InvalidOperation` en los comandos que migran se propaga sin pasar por el filtro de mensajes; revisar que no filtre cadenas de conexión.
- **IT-714 (revisión, PASA ciclo 2):** el análisis de contenido solo lee texto; un `.p12`/`.pfx` binario con otro nombre no se detecta (límite declarado). Los guiones de `central/**` no pueden escribir los literales `PRIVATE KEY` ni `Plataforma__Fiscal__CfdiExpress__` (solo se eximen `lib/comun.sh` y `lib/cifrado.sh`; nota en IT-715).

- **DEC-292 (decidido por Ortega, sin construir):** (a) valor inicial 15 % del parámetro `syn.version.confirmar_si_cambian_pct` (hoy nace sin valor; decidir si se siembra por migración de SYN o se captura al instalar); (b) purga del historial de accesos de PCs a los 12 meses (hoy no se purga nada; SPEC-CORE-001 A3 y DEC-283 O3). Cada uno necesita ficha con su especificación aprobada o enmienda.

- **Selector de usuarios por nombre en la Bitácora (mejora, sin especificación):** hoy el filtro pide el identificador completo (GUID); IT-721 solo valida el formato. Una búsqueda por nombre necesita especificación aprobada.

- **Demo: aplicación de saldo a favor de clientes a un documento (`fin_saldo_favor_aplicacion`):** IT-719 la dejó en `sinDatos`; el flujo existe en el generador pero está apagado (`taller.saldoFavorActivo`=0 en `Datos/complementos.json`) porque la regla RC-04 del validador no reconoce un documento pagado en parte con saldo a favor (2 violaciones). Para cerrarla: ficha propia que ajuste RC-04 (`Validacion/`), encienda la bandera y vuelva a exigir la tabla. Además `tal_control_calidad_prueba` queda en `sinDatos` en historiales de menos de 8 días (con 75 días trae filas).

- **IT-717 (respaldo del central), por IT-715:** el respaldo diario debe excluir `secretos/firma/` (la clave de firma vive en `secretos/firma/firma-versiones.pem`, no en `secretos/`) y `configuracion/firma-copias-confirmadas`; SPEC-INS-002 CA-5 dice que la clave de firma no entra en el respaldo diario.

- **IT-715, menores de la revisión de seguridad (Opus), sin hacer:** endurecimiento adicional de las unidades systemd del central, MySQL y Caddy (`ProtectSystem=strict`, `ProtectKernel*`, `PrivateDevices`, `RestrictAddressFamilies`, `CapabilityBoundingSet=`); iniciar MySQL con `--skip-networking` hasta fijar la contraseña de root; TOCTOU del paquete entre la verificación de la huella y su uso (documentado en el LEEME: el paquete debe estar en una carpeta de root).

- **IT-712, 1c:** el tope de 1 KB del cuerpo de `POST /pcs/{id}/renombrar` se comprueba solo por el metadato `IRequestSizeLimitMetadata` (el servidor de pruebas no aplica el límite; lo aplica Kestrel). Una prueba contra Kestrel real (arranque del anfitrión) cerraría el hueco. Además, la prueba concurrente 4 pasaría en serie; una barrera de arranque simultáneo la haría estricta.

- **IT-715, menores de la lectura final de seguridad (sin hacer):** en `probar-central-linux.sh`, `apt-get … || true` traga la falla (la detecta `falla` después); la guarda de VM desechable acepta `/home/runner` por sí sola; la coincidencia del `Location` de la redirección usa `$DOM` como expresión regular sin escapar.

- **IT-717, revisión de seguridad (Opus, 2026-12-17), pendientes de bajo riesgo:** `linux/lib/cifrado.sh:59-64` lee el archivo cifrado tres veces (etiqueta, HMAC, descifrado); si está en un volumen ajeno puede cambiar entre la verificación y el descifrado. Copiarlo una vez a local y verificar y descifrar esa copia. Además `cifrado.sh:84` extrae con tar sin `--no-same-permissions` y el manifiesto no rechaza enlaces ni entradas sobrantes. Archivo de IT-715 (no reservado por IT-717): ficha propia.
- **IT-717, ciclo 2 de seguridad (PASA), bajos pendientes:** (1) `central/respaldo.sh:117`: `set -C` sigue un enlace hacia algo que no es archivo regular (un FIFO); exige un servidor de archivos malicioso que adivine el nombre aleatorio y `PrivateDevices` limita el daño. Posible mejora: `[ ! -e ] && [ ! -L ]` o crear con `mktemp` en el destino. Además hay una ventana entre abrir_respaldo y el `mv` en la que el dueño del volumen puede cambiar el archivo ya verificado (integridad, no escritura de root). (2) `pruebas/probar-central-respaldo.sh` R-6b: planta nombres que nunca coinciden con el nombre aleatorio, así que no ejercita O_EXCL ni `mv -fT` sobre un enlace en el nombre final; plantar un enlace en `$DESTINO/$NOMBRE`.
- **IT-716, revisión de seguridad Opus (PASA, 2026-12-17), endurecimiento pendiente:** B1 `actualizar.sh:205-208`: `stat` sin `-L` y `chmod`/`chown` siguen enlaces; no corre el control de enlaces de `instalar.sh:203-209` antes de `exec 8>` (usar `[ ! -L … ]` y `chown -h`). B2 `actualizar.sh:72`: `cp -a` del paquete copia enlaces, modos y archivos especiales que la huella (`find -type f`) no cubre; rechazar `find ! -type f ! -type d` y `chmod -R go-w`. B3 `actualizar.sh:189,211`: el `RESPALDO` de la marca llega a `cargar_base` sin validar la ruta (`case "$RESPALDO" in "$RESP"/[0-9]*-v*.sql.gz)`). B4 (fuera de la reserva): ventana de más de 30 min entre la huella de `instalar.sh:140` y el uso del paquete, y `empaquetar-central.sh:120` arma el tar sin `--owner=0 --group=0 --numeric-owner`; copiar el paquete a un `mktemp -d` de root y validar la huella sobre esa copia. Informativo: la HUELLA viaja dentro del paquete (detecta daño, no autoría); firmar el paquete no lo pide SPEC-INS-002.
