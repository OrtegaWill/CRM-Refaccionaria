# SPEC-DEMO-001 — Instalación de pruebas y demostración con datos DEMO

| | |
|---|---|
| Módulo | Transversal (herramientas y operación); no agrega funciones al producto |
| Entrega | Apoyo a E1 (demostración y pruebas) |
| Estado | **Aprobada para D1 a D4** (2026-12-08, coordinador bajo DEC-251 y DEC-243): se aceptan las recomendaciones de §12 (D1 a D6). Ortega puede revocarlas. D1 se confirma con Ortega si cambia el volumen |
| **Enmienda DEC-257 y DEC-258 (2026-12-09)** | La demo es el modo 3 del instalador único, dentro del mismo paquete (§6.5, §7.1, §7.2, R6); la base se marca demo sin caducidad y solo deja de serlo con «restablecer a limpia». El estado **Aprobada** se conserva |
| Depende de | SPEC-INS-001 (instalador), SPEC-CORE-001/002, SPEC-SYN-001 (activación de PCs), especificaciones de los módulos poblados |
| Decisiones | DEC-251 (encargo y excepción DEMO), DEC-126 y DEC-128 (repositorio público, nada del cliente), DEC-110 (mutaciones), DEC-103 (limpieza) |
| Encargo | `docs/Demo-BD/PROMPT-instalacion-demo-v2.md` (manda); borrador original `docs/Demo-BD/generacion base de datos de pruebas.md` |
| Insumos de D0 | `docs/Demo-BD/inventario-funcional.md`, `docs/Demo-BD/instalacion-reloj-y-activacion.md` |

## 1. Objetivo
Un paquete «INSTALACIÓN DE PRUEBAS / DEMOSTRACIÓN» de una sucursal que se instala en Linux o Windows, trae una base ficticia
precargada y validada con 75 días de operación generados **por los flujos reales**, y permite entrar y recorrer la operación sin
capturar nada. Independiente de la instalación y de la base de producción.

## 2. Alcance
**Incluye:** generador reproducible (datos maestros e historial) que corre el servidor real en proceso con reloj sustituido;
validador de consistencia; volcado de la base y manifiesto; variante del instalador que envuelve al real; preparador que asigna
contraseñas aleatorias al instalar; guion único de regeneración; documentación sin secretos en `docs/Demo-BD/`.

**No incluye:** cambios al código productivo, al instalador real, al esquema ni a la autorización de equipos; CFDI ni timbrado
(inventario §3.12); taller más allá de lo que tiene rutas (sus pantallas, apagadas cuando se escribió este texto, van encendidas en toda instalación según la enmienda DEC-336 de §2 bis); enlace con la central; franja visual
«DEMO» en la interfaz (requiere cambio de producto, §12 DEMO-D5); el paquete binario dentro del repositorio.

## 2 bis. Taller (DEC-269, Ortega, 2026-12-13)

Sustituye lo que este documento diga sobre taller parcial o apagado. La demo trae, además de los datos anteriores:
técnicos, bahías y clientes con unidades; órdenes en cada etapa del tablero (incluidas retrasadas, rechazadas y
canceladas); diagnósticos; presupuestos autorizados, rechazados y complementarios; refacciones consumidas; calidad,
cierre, cobro y entrega; anticipos; garantías, reingresos e historial por unidad; recomendaciones pendientes, seguimiento
en CRM e indicadores en reportes. El taller va encendido ~~solo en la instalación de demostración~~ (texto histórico, enmendado). Datos inventados;
citas fuera (sin construir).

**Enmienda DEC-336 (2026-12-28, Ortega):** el taller va encendido en toda instalación, a partir del siguiente instalador (el que
incluya IT-1123); la demostración conserva `banderas.json` para `fis`, que no cambia (DEC-310), y el PAC sigue solo en modo demo
(DEC-295). La demostración sigue trayendo los datos del taller ya cargados. Apagar el taller para pruebas sigue siendo posible con
`banderas.json`. Hasta que exista ese instalador, el paquete ya publicado conserva el comportamiento anterior.

## 3. Reglas
- **R1 Flujos reales.** Todo dato de operación entra por rutas HTTP reales con sesión, permiso, `Idempotency-Key` (donde la ruta la
  admite), bitácora y evento. Ningún INSERT, UPDATE ni DELETE por SQL en tablas de operación. Excepciones cerradas: (a) lo que solo
  existe como servicio de aplicación de un comando del ejecutable (`PrimeraConfiguracion`, `GenerarCodigoDeLaPrimeraPc`,
  migraciones), invocado en proceso igual que el comando; (b) `RestablecerContrasena` en el preparador (§7, DEMO-D4).
- **R2 Reloj.** Solo se sustituye `IReloj` del anfitrión en proceso (`WebApplicationFactory<Program>`, compilación Release, entorno
  `Demo`). Nada más se reemplaza: ni verificador de dispositivo, ni repositorios, ni proveedores.
- **R3 Cronología.** La generación empieza en el día 0 (= `fin − días`) con la primera configuración y avanza sin retroceder; cada
  día cierra todos sus turnos con corte antes de avanzar.
- **R4 Datos ficticios y realistas (DEC-270; sustituye a la marca «DEMO» en nombres).** Ningún nombre ni descripción lleva
  «DEMO»: son inventados y verosímiles. Cada precio, existencia y aplicación es ficticio (DEC-251.1). Ningún dato del cliente
  real (DEC-128). La base se reconoce como de demostración por la marca `tipo=demo` o el manifiesto, no por los nombres.
- **R5 Secretos.** Ninguna contraseña, llave privada, token ni código se escribe en disco, registro, volcado, manifiesto ni repositorio.
  Las llaves privadas de las PCs del generador viven solo en memoria. Las contraseñas definitivas se generan **al instalar** y se
  muestran una vez (DEC-251.2).
- **R6 Protección contra producción.** El generador, el validador, el preparador y el instalador DEMO se niegan si la base no
  empieza con `demo_`; el instalador DEMO además se niega ante una carpeta, servicio o base de una instalación no DEMO (§7.2).
  *(Enmienda DEC-257/258: en el modo 3 del instalador la protección es: base vacía, marca `tipo=demo` y las negativas de §7.2 que sigan siendo aplicables. `instalar-demo.*` pasa a ser un envoltorio de `instalar --modo 3` y conserva el prefijo `demo_` como nombre por omisión; la herramienta «restablecer a limpia» se niega ante una base que no esté marcada demo.)*
- **R7 Solo lo implementado.** Se generan datos solo de lo marcado «se puede» en el inventario §4. Lo parcial se documenta, no se simula.
- **R8 Reproducible.** Misma versión del código + misma semilla + misma fecha de fin = mismos conteos y mismos totales por día.
- **R9 Fiscal.** Sin timbrado; sin PAC; RFC genéricos de prueba; ningún certificado ni llave.

## 4. Volumen (propuesta; **pendiente de dato**: Ortega dejó «[cifras]», DEMO-D1)
| Concepto | Propuesta |
|---|---|
| Organización / empresa / sucursal / cajas | 1 / 1 / 1 (`DEMO Matriz`, código `S1`) / 2 (`DEMO Caja 1`, `DEMO Caja 2`) |
| Almacenes | 2 (`DEMO Piso`, `DEMO Bodega`) para traspasos; parámetro `ven.almacen_venta` = Piso |
| Usuarios | 9: administrador, gerente, cajero ×2, vendedor, almacenista, comprador, administrativo (roles semilla copiados) + 1 vendedor desactivado |
| PCs | `GENERADOR DEMO` (administración), `DEMO Caja 1`, `DEMO Caja 2`, `DEMO Mostrador` |
| Productos | 600 en 12 categorías DEMO; ≥ 15 agotados, ≥ 30 bajo mínimo, ≥ 10 inactivos, ≥ 10 de alto valor; 2 listas de precios |
| Proveedores / clientes | 8 / 40 (público en general, frecuentes, talleres, empresas, 8 con crédito, 3 inactivos) |
| Historial | 75 días; ~900 ventas; 40 compras (≥ 10 con recepción parcial); ~60 devoluciones o cancelaciones; ajustes, mermas, 1 conteo, 3 traspasos |
| Caja | un turno por día y caja; retiros; arqueos; ≥ 5 cortes con diferencia autorizada |
| CRM / AUT | 6 etapas, 20 prospectos, 15 oportunidades, 40 tareas e interacciones / 1 paquete de versión DEMO con 5 marcas ficticias y ≥ 200 aplicaciones |

## 5. Escenarios (encargo §8; cada uno queda en `docs/Demo-BD/escenarios.md` con su resultado esperado)
| Escenario | Esperado | Cómo se genera |
|---|---|---|
| Producto agotado / bajo mínimo | Venta rechazada sin existencia (BR-INV-006); aparece en resurtido | Ventas hasta agotar; mínimos por `/inv/productos-almacen` |
| Producto inactivo | No se vende (422) | `POST /cat/conceptos/{id}/desactivar` y un intento |
| Descuento | Se aplica el mayor, nunca la suma | Reglas de descuento superpuestas |
| Varios métodos de pago | Pagos = total; cambio en efectivo | `POST /pos/ventas` con efectivo + tarjeta |
| Operación sin permiso | 403 registrado | Cajero intenta un ajuste |
| Caja cerrada / día anterior | 422 `pos.turno.de_dia_anterior` | Intento de cobro antes del corte |
| Devolución parcial y total | Inventario y caja revierten | `/ven/devoluciones` + `/pos/reembolsos` |
| Compra con recepción parcial | Compra `parcial`, inventario sube lo recibido | Dos recepciones |
| Diferencia en corte | 428 y autorización del gerente | Corte con faltante |
| Usuario inactivo | 401 al iniciar sesión | Vendedor desactivado |
| Dispositivo no autorizado | 403 `core.sesion.dispositivo_no_autorizado` | PC suspendida intenta sesión |
| Duplicado por idempotencia | Misma respuesta, sin segundo documento | Repetir `POST /pos/ventas` con la misma clave |
| Operación cancelada | Venta `cancelada`, compensaciones | `/pos/reembolsos` tipo cancelación |
Los rechazos se registran en el reporte de generación; no dejan documentos.

## 6. Contratos congelados (no cambian sin pasar por el coordinador)

### 6.1 Generador `Plataforma.Herramientas.GeneradorDemo` (D1 y D2)
- Ubicación: `refaccionarias-platform/src/backend/herramientas-demo/GeneradorDemo/`. Proyecto de consola Release; referencia
  `Plataforma.Anfitrion.Sucursal` y `Microsoft.AspNetCore.Mvc.Testing`. **No** entra al paquete de producción ni al DEMO.
- Mandatos: `generar`, `validar`, `volcar`. Cadena de MySQL **solo** por la variable `PLATAFORMA_DEMO_MYSQL` (cadena de
  administrador de la base `demo_*`), nunca como argumento.
  - `generar --base demo_<nombre> --semilla <entero> --dias <75> --fin <AAAA-MM-DD> --volumen propuesta|<archivo.json> --salida <carpeta> [--solo-maestros]`
  - `validar --base demo_<nombre> --salida <carpeta>` → `validacion.json` y `validacion.md` (encargo §7).
  - `volcar --base demo_<nombre> --salida <carpeta>` → `demo.sql.gz` y `manifiesto-demo.json`.
- Códigos de salida: `0` correcto; `2` uso incorrecto; `3` base sin prefijo `demo_` o no vacía al generar; `4` falla de una ruta
  (el registro dice ruta, código de error y paso); `5` validación con violaciones.
- Salida en `<salida>/`: `generacion.log` (JSON por línea: paso, ruta, estado, duración; **sin** cuerpos con secretos),
  `conteos.json`, `rechazos-esperados.json`.

### 6.2 Manifiesto `manifiesto-demo.json` (D2 lo escribe, D3 lo lee)
```json
{
  "formato": 1,
  "versionBackend": "<de VERSION o del ensamblado>", "versionFrontend": "<de package.json>", "commit": "<sha>",
  "huellaMigraciones": "<huella.sh de la carpeta de migraciones>", "versionGenerador": "<semver>",
  "generadoEn": "<ISO 8601 real>", "historial": { "desde": "AAAA-MM-DD", "hasta": "AAAA-MM-DD", "dias": 75, "semilla": 1 },
  "organizacion": { "nombre": "DEMO …", "razonSocial": "DEMO …", "identificadorFiscal": "<RFC genérico>",
                    "zonaHoraria": "America/Mexico_City", "moneda": "MXN", "preciosConImpuesto": true },
  "sucursal": { "codigo": "S1", "nombre": "DEMO Matriz" },
  "usuarios": [ { "nombreAcceso": "demo.admin", "nombre": "…", "rol": "Administrador de empresa", "activo": true } ],
  "conteos": { "<tabla o concepto>": 0 },
  "validacion": { "violaciones": 0, "reglas": 0 },
  "sha256Volcado": "<sha256 de demo.sql.gz>"
}
```
Sin contraseñas, llaves ni códigos. `usuarios` alimenta `docs/Demo-BD/usuarios-y-accesos.md` y el preparador.

### 6.3 Volcado `demo.sql.gz`
`mysqldump --single-transaction --no-create-db --routines --triggers --set-gtid-purged=OFF --no-tablespaces` de la base `demo_*`
completa (incluida la tabla de migraciones aplicadas); sin `CREATE USER` ni `GRANT` (los privilegios los da `migrar`).

### 6.4 Preparador `Plataforma.Herramientas.PreparadorDemo` (D3)
- Ubicación `refaccionarias-platform/src/backend/herramientas-demo/PreparadorDemo/`; se publica autocontenido dentro del paquete DEMO.
- Construye el anfitrión real con `AnfitrionSucursal.Construir` y `RelojSistema` (como `ComandosDelServidor`), con la configuración
  del servicio instalado; no abre red.
- `preparar --manifiesto <archivo>`: (1) se niega si la base configurada no empieza con `demo_` o el manifiesto no coincide con la
  base (organización y sucursal); (2) por cada usuario **activo** del manifiesto llama a `RestablecerContrasena` (contraseña temporal
  generada por el producto, cambio obligatorio al entrar); (3) imprime la tabla `usuario · rol · contraseña temporal · vence`
  **solo en la salida estándar**, una vez. Códigos: `0`, `2`, `3` (protección), `4` (falla del caso de uso).

### 6.5 Instalador DEMO (D3)
> **Enmienda DEC-257/258:** la demo se instala con el instalador único (`instalar.sh --modo 3` · `instalar.ps1 -Modo 3`), cuyo paquete lleva `demo/` siempre. `instalar-demo.sh|ps1` quedan como envoltorios delgados con la misma interfaz. Los parámetros de abajo siguen valiendo, y el modo 3 no acepta parámetros de negocio.
`refaccionarias-platform/instalador/demo/instalar-demo.sh` · `instalar-demo.ps1`; parámetros: `--direccion`, `--puerto` (8443),
`--carpeta` (`/opt/plataforma-demo` · `C:\PlataformaDemo`), `--nombre-servicio` (`plataforma-demo` · `PlataformaDemo`),
`--base-datos` (`demo_plataforma`), `--mysql-puerto` (3307, pendiente de verificar con `--mysql instalar`),
`--primera-pc-nombre`, `--primera-pc-tipo`, `--junto-a-otra-instalacion` (DEMO-D6). Lo demás sale del manifiesto.

## 7. Diseño de la variante del instalador (D3)
### 7.1 Secuencia
> **Enmienda DEC-257/258:** el paso 2 ya no "llama al instalador sin modificarlo": la secuencia es parte del instalador, en modo 3 y solo sobre base vacía en instalación nueva. Al terminar: `marca-instalacion fijar --tipo demo --catalogos cargados` (el volcado ya trae los catálogos, IT-471) y la base queda marcada demo **sin caducidad**. Reinstalar o actualizar no vuelve a cargar la demo.
1. Verificaciones (§7.2) y comprobación del paquete: `HUELLA` y `sha256Volcado`; `huellaMigraciones` del manifiesto = huella de
   `migraciones/` del paquete, si no **se rechaza** (respaldo de otra versión, encargo §9).
2. Llama al instalador real (`linux/instalar.sh` · `windows/instalar.ps1`, sin modificarlos) con los datos del manifiesto, la base
   `demo_*` y `--mysql instalar`. La contraseña temporal y el código que imprime el instalador real se descartan: la salida del
   instalador pasa por un filtro en memoria que oculta ese bloque y no se escribe a disco (líneas exactas: pendiente de verificar).
3. Detiene el servicio; vacía la base `demo_*` y carga `demo.sql.gz` con la cuenta de migrar (`secretos/migrar.env`, como la
   recuperación manual del `LEEME.md`); corre `comando migrar` (concede privilegios y aplica pendientes) y `comando verificar-datos`
   (debe decir `PASA`); arranca el servicio y comprueba `GET /api/v1/core/salud`.
4. `PreparadorDemo preparar` (§6.4) y `comando codigo-primera-pc --nombre <…> --tipo <…> --sucursal S1 --confirmar`.
5. Pantalla final: URL, aviso «DEMO, no usar en operación», tabla de usuarios y contraseñas temporales, código de la PC, huella
   de la autoridad local. Registro `registro/instalacion-demo.log` con pasos y resultados, **sin** contraseñas ni código.
### 7.2 Protección contra producción
> **Enmienda DEC-257/258:** además de lo que sigue, el modo 3 se niega si la base tiene datos (no solo una base de demostración) y la herramienta «restablecer a limpia» exige la palabra `RESTABLECER`, respaldo verificado y marca demo (SPEC-INS-001 §4.1).
Se niega (sin cambiar nada) si: la base no empieza con `demo_`; la base existe con tablas y no tiene la marca `tipo=demo` ni el manifiesto de demostración (DEC-270);
la carpeta tiene `configuracion/parametros-instalacion.env` con una base sin `demo_`; la carpeta o el servicio son los de omisión
de producción (`/opt/plataforma`, `C:\Plataforma`, `plataforma-sucursal`, `PlataformaSucursal`); existe otra instalación en el
equipo y no se dio `--junto-a-otra-instalacion` (DEMO-D6); el puerto está ocupado.
### 7.3 Regeneración en un comando
> **Enmienda DEC-258:** el paquete resultante es el instalador normal con `demo/` incluido (todo en uno); IT-488 mide tiempo y tamaño reales.
`instalador/demo/regenerar-demo.sh --semilla N --fin AAAA-MM-DD --version X --salida <carpeta fuera del repo>`: compila Release,
crea una base `demo_gen_<fecha>` en un MySQL de trabajo (proyecto de Compose propio, que borra al terminar; DEC-103), `generar`,
`validar` (falla con violaciones), `volcar`, arma el paquete normal con `comun/empaquetar.sh` y le agrega `demo/`
(`demo.sql.gz`, manifiesto, preparador publicado, guiones), y escribe `HUELLA`. Resultado: `instalacion-demo-<versión>-<rid>.{tar.gz|zip}`.

## 8. Criterios de aceptación (medibles)
| Id | Criterio | Comprobación |
|---|---|---|
| AC-DEMO-01 | Solo se generan datos de lo implementado | Revisión contra `inventario-funcional.md` §4; cero filas en `fis_comprobante`, `fis_cola` y `tal_orden` (DEC-269: `tal_orden` sí lleva filas, según §2 bis) |
| AC-DEMO-02 | Volúmenes alcanzados | `conteos.json` ≥ §4 (o lo confirmado) |
| AC-DEMO-03 | Catálogos funcionales poblados y visibles | Por cada pantalla con bandera encendida, una lista no vacía (recorrido de D4) |
| AC-DEMO-04 | Consistencia | `validar` con 0 violaciones en las reglas del encargo §7 y `verificar-datos` = `PASA` |
| AC-DEMO-05 | Fechas | Primer y último `fecha_local` de ventas = `historial.desde`/`hasta`; ningún documento de operación con fecha real de generación |
| AC-DEMO-06 | Restaurable | Instalación limpia en Linux (Docker) y Windows (CI) carga el volcado y `verificar-datos` pasa |
| AC-DEMO-07 | Instalación desde cero | Termina con código 0, muestra URL, contraseñas temporales y código una sola vez; el registro no los contiene |
| AC-DEMO-08 | Protección | El instalador DEMO se niega ante cada caso de §7.2 (prueba negativa por caso) sin cambiar nada |
| AC-DEMO-09 | Flujos de punta a punta | En la demo instalada: abrir turno, vender, cobrar, devolver, comprar, recibir, ajustar, kardex, corte, cierre y reportes |
| AC-DEMO-10 | Sin secretos ni datos reales | Detector de secretos limpio sobre repo, volcado, manifiesto y registros; búsqueda de nombres del cliente vacía |
| AC-DEMO-11 | Reproducible | Dos generaciones con la misma semilla y fecha: `conteos.json` y totales por día idénticos |
| AC-DEMO-12 | Versión | Un paquete con `huellaMigraciones` distinta se rechaza |
| AC-DEMO-13 | Reporte | `docs/Demo-BD/reporte-validacion.md` con ejecutadas, aprobadas, fallidas, pendientes y limitaciones |

## 9. Reparto por iteraciones y archivos reservados
Rutas relativas a la raíz del repositorio. `HD/` = `refaccionarias-platform/src/backend/herramientas-demo/`.

| It. | Contenido | Agente | Reserva exacta | Depende |
|---|---|---|---|---|
| **IT-443 (D1)** | Anfitrión de generación (reloj, Release, entorno `Demo`), cliente de API con sesión, firma de PC e idempotencia; primera configuración, PCs, usuarios y roles, parámetros, catálogos, series, CAT, TER, INV (almacenes y apertura), FIN (líneas), CRM (etapas), AUT (paquete DEMO); esqueleto del preparador | programador-1 | Crea `HD/GeneradorDemo/**`, `HD/GeneradorDemo.Pruebas/**`, `HD/PreparadorDemo/Plataforma.Herramientas.PreparadorDemo.csproj`, `HD/PreparadorDemo/Program.cs`, `HD/PreparadorDemo/Preparador.cs` (esqueleto: devuelve 2), `HD/LEEME.md`, `docs/Demo-BD/generacion.md`, `docs/Demo-BD/usuarios-y-accesos.md`. Modifica `refaccionarias-platform/src/backend/Plataforma.sln` (**compartido**) | D0 aprobado |
| **IT-444 (D2)** | Historial de 75 días con reloj, escenarios §5, validador §7 del encargo, volcado y manifiesto | programador-1 | Crea `HD/GeneradorDemo/Historial/**`, `HD/GeneradorDemo/Validacion/**`, `HD/GeneradorDemo/Paquete/**`, `HD/GeneradorDemo.Pruebas/Historial/**`, `HD/GeneradorDemo.Pruebas/Validacion/**`, `docs/Demo-BD/escenarios.md`, `docs/Demo-BD/catalogo-de-la-base.md`. Modifica `HD/GeneradorDemo/Program.cs`, `HD/LEEME.md` | IT-443 fusionada |
| **IT-445 (D3)** | Instalador DEMO (Linux y Windows), protección, regeneración, preparador, prueba de CI | programador-2 | Crea `refaccionarias-platform/instalador/demo/**`, `.github/workflows/instalador-demo.yml`, `docs/Demo-BD/guia-instalacion-demo.md`. Modifica `HD/PreparadorDemo/Preparador.cs` y crea `HD/PreparadorDemo/Preparacion/**` **después** de fusionarse IT-443 (fase B); la fase A (guiones) empieza en paralelo con IT-443 | D0; fase B tras IT-443 |
| **IT-446 (D4)** | Validación integral en entorno limpio, reporte, notas de versión | revisor + coordinador; aprobador | Crea `docs/Demo-BD/reporte-validacion.md`, `docs/Demo-BD/notas-de-version.md` | IT-444 y IT-445 |
Ningún archivo de `refaccionarias-platform/instalador/{linux,windows,comun}`, `src/backend/{Modulos,Compartido,Anfitrion.*}`,
`database/`, `src/frontend/` ni `Directory.Packages.props` se toca en D1-D4. Si una prueba de Arquitectura objeta los proyectos
nuevos, el programador se detiene y avisa (archivo fuera de reserva).

## 10. Mutaciones que deben morir (DEC-110: seguridad, dinero, inventario, contratos)
- D1: M1 aceptar una base sin `demo_`; M2 escribir una contraseña o una llave en `generacion.log`; M3 repetir `generar --solo-maestros` crea duplicados en rutas no idempotentes.
- D2: M4 el validador no detecta saldo ≠ suma de movimientos; M5 no detecta pagos ≠ total; M6 historial con el reloj real (AC-DEMO-05).
- D3: M7 aceptar una base sin `demo_`; M8 seguir con una carpeta de producción; M9 escribir contraseñas en el registro; M10 aceptar otra `huellaMigraciones`.

## 11. Limitaciones conocidas (no son falla)
Bitácora de CORE/SYN con fecha real (instalacion-reloj-y-activacion.md §3.3); semillas con fecha de migración; historia que termina
en la fecha de generación; sin CFDI; taller según §2 bis (DEC-269, enmendada por DEC-336); sin franja visual DEMO; catálogo vehicular solo ficticio.

## 12. Decisiones que requieren a Ortega (recomendación entre corchetes)
- **DEMO-D1** Volumen (§4). [La propuesta de §4.]
- **DEMO-D2** Fiscal fuera de la demo: sin CFDI ni simulador (no existe en Release). [Aceptar; las ventas quedan sin comprobante.]
- **DEMO-D3** La historia termina en la fecha de generación; se regenera por versión. [Aceptar.]
- **DEMO-D4** Contraseñas al instalar por el caso de uso real `RestablecerContrasena`, invocado por el preparador en proceso (sin
  ruta HTTP, porque nadie tiene sesión todavía); son temporales y piden cambio al entrar. [Aceptar.]
- **DEMO-D5** Marca DEMO solo en los datos, sin franja en la interfaz (la franja sería cambio de producto, otra ficha). [Aceptar.]
- **DEMO-D6** ¿Puede la demo instalarse en un equipo que ya tiene una instalación (con carpeta, servicio, puerto y MySQL propios)?
  [Por omisión se niega; con `--junto-a-otra-instalacion` coexiste sin tocar la otra.]

- **Excepción aceptada (coordinador, 2026-12-08, DEC-251):** el generador (herramienta de demo, no expuesta por HTTP) puede llamar `RestablecerContrasena` en proceso para recuperar la sesión del administrador al reanudar; la contraseña queda solo en memoria. Complementa la R1 del preparador.

- **Confirmado por Ortega (2026-12-08):** volumen 600 productos, 40 clientes, 8 proveedores, 9 usuarios y 75 días; RFC genérico `XAXX010101000` (**enmendado el 2026-12-16, DEC-291:** ese RFC queda solo para el público en general; clientes, proveedores y talleres llevan RFC inventados con estructura válida y dígito verificador deliberadamente incorrecto, y los teléfonos son de 10 dígitos variados no marcables); la historia termina en la fecha de generación y se regenera por versión (DEMO-D1 a D3). Ya no son propuesta.
