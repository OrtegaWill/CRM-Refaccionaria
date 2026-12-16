# herramientas-demo (IT-443 D1, IT-444 D2; SPEC-DEMO-001)

Herramientas de la instalación de demostración. No viajan en el paquete de producción. Todo dato es ficticio; desde IT-588 (DEC-270) los nombres son verosímiles y **no** llevan «DEMO»: la base se reconoce por su marca `core_instalacion_marca` `tipo=demo`.

## Generador (`GeneradorDemo`)
- `generar --base demo_<n> --semilla <n> --dias 75 --fin AAAA-MM-DD --volumen propuesta|<json> --salida <carpeta> [--solo-maestros] [--migraciones <ruta>]`.
  La cadena de MySQL (administrador) solo por `PLATAFORMA_DEMO_MYSQL`. Salida: `generacion.log` (JSON por línea, sin cuerpos), `conteos.json` (de la base), `rechazos-esperados.json`.
- Códigos: 0 correcto; 2 uso; 3 base sin `demo_`, con datos que no son DEMO, con variables `Plataforma__*` o MySQL no local ni declarado (nada se crea); 4 falla de una ruta o excepción inesperada (solo su tipo); 5 validación con violaciones.
- Levanta el servidor real en proceso (`WebApplicationFactory<Program>`, Release, entorno `Demo`). Único reemplazo: `IReloj` (`RelojDeGeneracion`, día 0 a las 08:00 local, solo avanza). Tareas periódicas apagadas por su configuración.
- Pasos: primera configuración y `codigo-primera-pc` (servicios de los comandos), `POST /syn/activacion` con ECDSA P-256 en memoria, sesión con desafío firmado, contraseña aleatoria en memoria; usuarios con roles copiados; motivos; parámetros; CAT, TER, FIN, INV (apertura simulada y aplicada), POS (cajas), CRM (etapas), AUT (paquete ZIP ficticio).
- Idempotencia: `Idempotency-Key` determinista `demo-<semilla>-<paso>`; en rutas no idempotentes (usuarios, roles, PCs, parámetros) se consulta antes.
- Secretos: `Secretos` registra contraseñas, tokens y códigos; `RegistroDeGeneracion` se niega a escribir una línea que los contenga.

## Catálogos del SAT dentro de la base (IT-471, DEC-252)
- `generar` carga `instalador/catalogos/catalogos-sat.zip` (o `--catalogos <zip>` / `PLATAFORMA_DEMO_CATALOGOS`) tras las migraciones, con el mismo `CargadorDeCatalogos` que `cargar-catalogos-fiscales` (sin reactivar): repetir o correr el comando del instalador después da «ya estaban cargados». Antes comprueba que el SHA-256 del ZIP sea el de `ORIGEN.md` (si no, código 4 y no carga nada). `CatalogosSatDeLaDemo.cs`.
- `conteos.json`: `fis_catalogo_version.vigente`, `fis_catalogo_valor`, `fis_catalogo_valor.catalogos`; el manifiesto trae `catalogosSat` (huella, publicación, filas, filas por catálogo). Regla `RC-13`: versión vigente única, los 17 con filas y la suma igual a las filas de la versión. Solo datos de catálogo: lo fiscal sigue apagado.

## D2 (IT-444): historial, validar, volcar
- `generar` sin `--solo-maestros`: maestros y luego `Historial/` del día `fin − días + 1` al `fin` (`historial.json`: desde, hasta, días, semilla). Por día: turnos 09:00 (caja 2 la opera el gerente un día de cada cinco), 12 ventas (contado, tarjeta + efectivo, una a crédito), a media mañana almacén y compras, a media tarde arqueo, devolución o cancelación con autorización, abonos y retiro, CRM, a las 18:45 facturas y pagos de proveedor (administrador), corte a las 19:00 (faltante autorizado cada 15 días).
- Personal (`Historial/Personal.cs`): en el día 0 el administrador restablece las contraseñas de cajeros, gerente, almacenista, comprador, vendedor y administrativo, y cada quien la cambia por una aleatoria en memoria. El administrador usa la suya de la corrida (`ContextoDeGeneracion.PrimeraContrasenaAleatoria`). Las sesiones se renuevan cada 5 minutos del reloj (el acceso vence a los 15).
- Autorizaciones (428): `Personal.ConAutorizacionAsync`. Otra persona aprueba en `/core/autorizaciones/{id}/aprobar` y se repite con la misma clave (un 428 no queda guardado).
- Escenarios de §5: `Historial/Escenarios.cs`, el último día. Se registran en `rechazos-esperados.json` y se describen en `docs/Demo-BD/escenarios.md`.
- **Reanudación por día:** un día con sus dos turnos cortados se recorre sin escrituras; solo se aplica su plan al estado (existencias, compras, deudas). El primer día incompleto se repite con las mismas claves. Si un día quedó a medias después de una autorización, la clave guarda el cuerpo con `autorizacionIds`: hay que usar una base nueva.
- `validar --base --salida`: reglas RC-01 a RC-20 (`Validacion/ReglasDeConsistencia.cs`, puras) + las `IVerificacionDeDatos` del servidor en proceso (= `verificar-datos`) → `validacion.json`/`.md`; código 5 con violaciones.
- `volcar --base --salida`: valida, `mysqldump` (§6.3, contraseña en archivo de opciones 0600 temporal) a `demo.sql.gz` y `manifiesto-demo.json` (§6.2; `huellaMigraciones` = `huella.sh`).
- m9: `Plataforma:Fiscal:CfdiExpress:Activo=false` y tareas fiscales apagadas también con `UseSetting` (el servidor lee configuración antes de `Build()`). m10: MySQL local o el declarado en `PLATAFORMA_DEMO_MYSQL_SERVIDOR` (`servidor:puerto`).

## Taller (IT-583; SPEC-DEMO-001 §2 bis, DEC-269)
- Maestros: `MaestrosDeTaller.cs` (tipo y 12 unidades de clientes con crédito, técnicos = los cuatro mecánicos (IT-718; claves `demo.mecanico1` a `4`), 4 bahías, 3 servicios con precio, `tal.presupuesto_vigencia_dias` = 15). Usuarios nuevos: asesor, jefe de taller y cuatro mecánicos (roles semilla de core/0016 copiados; accesos reales en `textos.json` `personal`).
- Historial: `Historial/OperacionesDeTaller.cs`, una orden por día: `MananaAsync` tras la venta 1, `TardeAsync` tras la venta 8 (`Jornada.Taller`). Perfil por día (`PerfilDe`): las 10 últimas en una etapa del tablero; antes, variantes por `dia % 10` (1 parcial, 3 cancelada, 5 anticipo, 7 complementario, 9 garantía). Cobros y anticipos en la caja 1 (suman a `TurnoDelDia.Efectivo`). El estado de existencias descuenta lo reservado al autorizar y suma lo devuelto.
- Validación: RC-14 (34 escenarios con filas; con historial corto, los que caben en sus días) y RC-15 (consumo = entregas − devoluciones; cada una con su movimiento de INV). RC-04 admite el documento del taller por cobrar; pagado + anticipos aplicados ≤ total.
- Reanudación por fase: la mañana y la tarde corren enteras entre dos ventas. Si la orden ya existe, la mañana no se repite; si ya está en su estado final, la tarde tampoco (solo se aplica su plan, y el efectivo cobrado vuelve al turno). Las versiones van leídas con GET: una fase cortada a la mitad (falla, no la interrupción de prueba) exige base nueva.
- La bandera `taller` de las pantallas es de compilación (`src/frontend/.../entorno.ts`): encenderla solo en la demo exige tocar `src/frontend`/`angular.json` (fuera de la reserva de IT-583).

## Datos realistas (IT-588, DEC-270)
- Listas editables sin tocar el código en `GeneradorDemo/Datos/` (se copian junto al ejecutable): `catalogo.json` (12 familias de vehículo pesado con plantillas y medidas, 15 marcas inventadas, unidades con clave SAT, alto valor), `terceros.json` (organización, clientes, proveedores, prospectos, contactos, direcciones, emisor y receptores con RFC de prueba del SAT), `textos.json` (personal, PCs, almacenes, CRM, taller, catálogo vehicular, motivos y textos de operación), `pantallas.json` (tablas por módulo que exige RC-17 y lo que queda sin datos con su motivo: REP, `fis_comprobante`, `syn_enlace`). Lector: `DatosDeLaDemo.cs`.
- Códigos: `<prefijo de marca>-<n>`; barras EAN-13 con prefijo GS1 `20` (uso interno). RFC de terceros: el genérico `XAXX010101000` y teléfonos con `00…` (pendientes de IT-718 tarea 6: D-RFC y D-TEL de Ortega); correos `@example.com`; direcciones con localidades y CP reales de `terceros.json` `localidades` (IT-718).
- **Marca:** el generador fija `tipo=demo` con `IMarcaDeInstalacion` (servicio del comando `marca-instalacion`, excepción R1 a) tras cargar los catálogos (`MarcaDeLaDemo.cs`). La reanudación y el preparador miran la marca, no los nombres. PC del generador: `PC GENERADORA[ n]`.
- **FIS** (`MaestrosDeFiscal.cs`, sin timbrado): emisor y lugar de expedición, unidades (`H87`, `SET`, `LTR`, `KT`, `E48`), IVA (`002`, Tasa 0.16), formas de pago de CORE con clave de `c_FormaPago`, clave de producto del SAT por concepto (las de `catalogo.json`, validadas por el servidor contra el catálogo cargado; servicios `78181500`) y 4 receptores.
- **TER:** contacto y dirección de entrega por cliente de crédito, proveedor y cliente con datos fiscales.
- Validación: RC-16 (ninguna columna de texto dice demo, ejemplo, ficticio ni «de prueba», sin importar mayúsculas: `ReglasDeConsistencia.PatronDeTextoDeDemo`; salvo catálogos del SAT, XML, idempotencia, bitácoras, `core_instalacion_marca`, `core_parametro_definicion` y las semillas del producto de `core_moneda` y `core_forma_pago` con `empresa_id` nulo; además CP `00000` y, cuando la tarea 6 lo encienda, teléfonos de ceros) y RC-17 (tablas de `pantallas.json` con filas; las de historial solo con historial).

## Facturación en el sandbox (IT-591, DEC-271)
- Emisor = el de pruebas ya dado de alta en la cuenta del sandbox (`CACX7605101P8`, régimen 612, CP `36257`); la sucursal usa ese CP (el proveedor lo exige con RFC genérico). Receptor 4: `EKU9003173C9`. Los cuatro receptores timbraron el 2026-12-13.
- La base no lleva llave ni credencial (RC-18: emisor en `pruebas`, `fis_credencial` vacía, CP de la sucursal = CP del emisor). La configuración del adaptador la pone el instalador solo en la demo (`instalador/linux/lib/comun.sh` `fiscal_demo`, `windows/lib/comun.ps1` `Fiscal-Demo`).
- `GeneradorDemo.Pruebas/FacturacionEnElSandboxPruebas`: base de un día, servidor con esa configuración, una venta por receptor timbrada. Solo con `PLATAFORMA_SANDBOX_CFDIEXPRESS_LLAVE` (ruta) y `_URL`. Sustitutos: certificado generado para el RFC (el dueño sube el CSD de pruebas del SAT) y `UPDATE fis_emisor SET proveedor` (no hay ruta).
- Guía para el dueño: `docs/guia-prueba-facturacion.md`.

## Cotizaciones y compra por orden (IT-595, DEC-270)
- **Cotizaciones de mostrador** (`Historial/OperacionesDeCotizacion.cs`): tras la venta 4, el vendedor cotiza dos piezas con existencia a un cliente con crédito. `día % 5 = 2`: convertida (venta de contado por `POST /pos/ventas` con `cotizacionId` en la caja 2, que ese día opera el gerente: el cajero no tiene `ven.cotizacion.consultar_todas` y la cotización de otro vendedor le da 404); `día % 4 = 3`: perdida (motivo `perdidaCotizacion`); las demás abiertas. Vigencia `ven.cotizacion_vigencia_dias` = 5 (maestro en `MaestrosDeOperacion`): la del día 0 vence en el día 6.
- **Vencimiento:** la tarea `ven.cotizaciones.vencer` está apagada en la generación; al abrir cada día se corre su servicio (`VencerCotizaciones` con `ITareasProgramadas`) en proceso con el reloj sustituido. Excepción a R1 nueva (servicio de una tarea del servidor, sin ruta HTTP): pendiente de aprobar por el coordinador.
- **Compra por orden** (`Historial/OperacionesDeCompraPorOrden.cs`), días 0, 4, 8…: requisición (el administrador: solo él tiene `com.requisicion.registrar`), dos cotizaciones de proveedor (la segunda 6 % más cara), orden con la más barata, confirmar (el comprador no tiene `com.compra.autorizar`: 428 y aprueba el administrador) y enviar. La compra que crea el envío se recibe con la recepción de E1 (`CompraDelPlan` con `OrdenId`, número de plan 500 + n): la orden non, la mitad y el resto dos días después; la factura del proveedor al completarse. Días 3, 11, 19…: el comprador rechaza una requisición.
- Compra y líneas de la orden los crea el servidor: antes de recibir se leen con GET (`ResolverCompraAsync`), también al reanudar.
- Validación: `ven_cotizacion`, `com_requisicion`, `com_cotizacion_proveedor` y `com_orden` pasan a exigidas en RC-17; RC-19 (escenarios: vigente, convertida, perdida, vencida, requisición atendida y rechazada, cotizaciones comparables, orden autorizada, parcial y recibida; con historial corto, los que caben) y RC-20 (lo recibido por línea de orden ≤ lo ordenado; cada recepción con su entrada en INV igual a lo recibido sin dañado).

## Excepciones a R1 (aprobadas por el coordinador)
- Servicios de aplicación de los comandos (`PrimeraConfiguracion`, `GenerarCodigoDeLaPrimeraPc`, `marca-instalacion`) en proceso.
- **Reanudación:** si la base ya estaba configurada, el generador llama en proceso a `RestablecerContrasena` del administrador para recuperar su sesión (sin ruta HTTP; la temporal solo vive en memoria).
- Lecturas por SQL (solo SELECT): id del administrador, nombres de PCs del generador, conteos.

## Trampas
- Una clave de idempotencia repetida con otro cuerpo da 422: usa una base nueva tras una corrida fallida.
- Cada corrida registra su propia PC del generador (`PC GENERADORA`, `PC GENERADORA 2`…): el nombre es único y la llave anterior ya no existe.
- Contraseñas: 4 a 8 caracteres (DEC-085). Claves de catálogo de CORE: 1 a 20. Clientes: `confirmaDistinto`. Rol Comprador: alcance de empresa.
- `Entrada.Main` y no instrucciones de nivel superior: chocarían con el `Program` del servidor.
- Pruebas: `GeneradorDemo.Pruebas`, contra `PLATAFORMA_MYSQL_PRUEBAS`, base `demo_*` propia que se borra.

## Preparador (`PreparadorDemo`)
Implementado en IT-445 fase B: ver `PreparadorDemo/LEEME.md`.

## Textos verosímiles (IT-718, DEC-270)
- **Accesos:** la clave interna `demo.*` vive solo en el código del historial; `textos.json` `personal` la traduce a `{ acceso, nombre, rol, desactivado }` y `DatosDeLaDemo.Acceso(clave)` da el nombre de usuario real (inicial y primer apellido, p. ej. `relizondo`). 15 usuarios: los cuatro mecánicos se suman a `Personal.PrepararAsync` aunque `Historia.Accesos` no los liste. El manifiesto y el preparador leen `core_usuario`, no esta tabla.
- **Personas:** `MaestrosDeTerceros.NombreDePersona(n, semilla)` combina `nombresDePila` y `apellidos` (permutación sin repetir nombre completo). Rangos de `n`: clientes 0 a 39, prospectos 500+, contactos de prospecto 600+, contactos de empresa 1000+ y 3000+. TER crea un contacto con el nombre del tercero al dar de alta con teléfono: en una empresa se renombra por `PUT /ter/terceros/{id}/contactos/{cid}`.
- **Catálogo:** cada plantilla trae `detalles`; descripción = nombre, marca y detalle (sin código). El par (nombre, marca) es único: si la marca de la rotación ya está usada se toma la siguiente.
- **Taller:** listas de ≥12 hallazgos y motivos y ≥6 de síntomas, calidad, terminado y pausa; `OperacionesDeTaller.TextoDelDia(j, ruta)` elige `(día + n) % tamaño`.
- **Pendiente (tarea 6):** RFC y teléfonos verosímiles esperan D-RFC y D-TEL de Ortega; `Validador.TelefonosVerosimiles` enciende la revisión de teléfonos en RC-16.
- Trampa: la consulta de RC-16 duplica la barra invertida del patrón para MySQL (`\\b`); `ConsultaDeTexto` lo hace.
