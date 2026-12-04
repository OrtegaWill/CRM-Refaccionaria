# Auditoría de lectura: áreas restantes (IT-199)

- **Fecha:** 2026-12-04. Revisión estática; no se compiló ni se corrieron pruebas.
- **Alcance:** sesiones y eventos de Sincronización, bitácora de Finanzas, contratos entre módulos, apertura por CSV, reposición y compra, cifrado y confianza de PC del instalador.
- **Fuera:** consultas de Terceros, Catálogo y Automotriz y SQL de reportes (las revisa otra sesión).
- Rutas: `M/` = `refaccionarias-platform/src/backend/Modulos/`; `I/` = `refaccionarias-platform/instalador/`.
- «Programable sí» significa que no necesita decisión de negocio ni enmienda de especificación.

## Resumen

| Id | Gravedad | Área | Programable sin decisión |
|---|---|---|---|
| AP-1 | Alta | Apertura | Sí |
| CM-1 | Alta | Contratos entre módulos | Sí en la parte de procesos abiertos; revisar el texto de la matriz |
| AP-2 | Media | Apertura CSV | Sí |
| IN-1 | Media | Instalador, autoridad local | No |
| IN-2 | Media | Instalador, vigencia del certificado | No |
| SY-1 | Baja | Sincronización, desafíos | No |
| SY-2 | Baja | Sincronización, intentos de activación | No |
| SY-3 | Baja | Sincronización, última actividad | Sí |
| FI-1 | Baja | Finanzas, bitácora de saldos a favor | Sí |
| FI-2 | Baja | Finanzas, bitácora de la devolución a crédito | Sí |
| FI-3 | Baja | Finanzas, aviso de vencidos | Sí |
| RP-1 | Baja | Reposición, bitácora | Sí |
| RP-2 | Baja | Reposición, almacenes inactivos | No |
| IN-3 | Baja | Instalador, confianza en PC Linux | Sí |

## Apertura por CSV

### AP-1. La condición «sin movimientos» no se vuelve a comprobar con los saldos bloqueados (Alta)
- **Dónde:** `M/Inventarios/Inventarios.Aplicacion/Apertura.cs:250` (validación) y `:280` (bloqueo). `Libro.cs` no repite la condición.
- **Qué pasa:** la lectura se hace antes de bloquear, con lectura confirmada. Dos aplicaciones distintas y simultáneas del mismo producto y almacén pueden pasar las dos y duplicar la existencia inicial. La clave de idempotencia solo cubre la repetición de una misma petición, y el origen lleva un identificador de carga nuevo, así que la llave única del libro tampoco lo impide.
- **Corrección:** repetir la consulta de movimientos después de `BloquearAsync` y fallar con `inv.apertura.concepto_con_movimientos`. Prueba de concurrencia con límite de tiempo.
- **Programable sin decisión:** sí.

### AP-2. Las columnas sobrantes de una fila se ignoran sin aviso (Media)
- **Dónde:** `Apertura.cs:168-176`.
- **Qué pasa:** el encabezado se exige exacto, pero una fila con más de tres celdas se acepta y se usan las tres primeras. Un importe mal separado puede cargarse truncado como costo sin ningún error en la simulación.
- **Corrección:** error por fila cuando haya celdas con contenido después de la tercera. Prueba unitaria.
- **Programable sin decisión:** sí.

## Contratos entre módulos

### CM-1. Se puede deshabilitar INV o FIN con operaciones vivas, y las correcciones de venta omiten su parte sin avisar (Alta)
- **Dónde:** `M/Core/Core.Aplicacion/Transversales/Modulos.cs:100-108` solo consulta `IProcesosAbiertos`, y la única implementación es `M/Fiscal/Fiscal.Aplicacion/Comprobantes/RestriccionesFiscales.cs:31`. `M/Ventas/Ventas.Aplicacion/CancelarVenta.cs:131` y `:161`; `DevolverVenta.cs:541`.
- **Qué pasa:** `arquitectura-modular.md` (tabla de deshabilitar) exige que no haya procesos abiertos y nombra turnos, órdenes y traspasos; INV, FIN y POS no declaran los suyos. VEN no depende obligatoriamente de INV ni de FIN, así que se pueden apagar. Después, cancelar una venta que tuvo salida o crédito termina bien sin regresar la existencia o sin cancelar el documento por cobrar, y la devolución trata el adeudo como cero.
- **Corrección:** (1) `IProcesosAbiertos` en INV (traspasos, conteos y reservas abiertos), FIN (documentos y saldos a favor con saldo) y POS (turnos abiertos). (2) En cancelar y devolver, si el documento original movió inventario o es a crédito y el contrato no está disponible, responder 422 en vez de omitir.
- **Programable sin decisión:** sí lo que la arquitectura ya pide (traspasos, turnos) y el rechazo del punto 2. Qué más cuenta como proceso abierto lo confirma el coordinador.

Lo demás revisado quedó bien: las llamadas a `CompensarAsync`, `ReducirSaldoDeDocumentoAsync`, `CancelarDocumentoPorCobrarAsync` y `RegistrarAsync` encontradas propagan el fallo. Una llamada anidada no revierte por sí sola (`Compartido/Datos/ConexionOperacion.cs`), de modo que esa propagación es obligatoria en todo consumidor nuevo.

## Sincronización: sesiones y eventos

### SY-1. La emisión de desafíos no limita por origen (Baja)
- **Dónde:** `M/Sincronizacion/Sincronizacion.Api/RutasDeActivacion.cs:30`; tope por PC en `Sincronizacion.Infraestructura/Repositorios/Repositorios.cs` (`RepositorioDesafios.AgregarAsync`).
- **Qué pasa:** el único tope es la cantidad de desafíos vivos por PC, descartando los más viejos; eso afecta la disponibilidad del inicio y la renovación. `M/Sincronizacion/LEEME.md` dice que activación y desafíos tienen límite de intentos; solo la activación lo tiene.
- **Corrección:** límite por origen en la emisión y corregir el resumen del módulo.
- **Programable sin decisión:** no: SPEC-SYN-001 no fija cifras.

### SY-2. Los intentos de activación se cuentan solo por origen (Baja)
- **Dónde:** `Repositorios.cs` (`RepositorioIntentosDeActivacion.ContarAsync`); `CasosDeUsoDeActivacion.cs` (`EsperandoAsync`). `registro-decisiones.md:153` (DEC-112, punto 5) y SPEC-SYN-001 dicen «por IP y por código».
- **Corrección:** implementar el conteo por código o enmendar la decisión. Además, `syn_intento_activacion` no tiene purga.
- **Programable sin decisión:** no.

### SY-3. La última actividad de la PC se anota antes de validar la sesión (Baja)
- **Dónde:** `refaccionarias-platform/src/backend/Anfitrion.Sucursal/Canal/CanalDePeticionesMiddleware.cs:148-151`.
- **Qué pasa:** el identificador de la PC no es secreto (ADR-016), así que el dato «última actividad» no prueba que esa PC operó.
- **Corrección:** anotar la actividad después de comprobar sesión y correspondencia de la PC (paso 3).
- **Programable sin decisión:** sí.

Bandeja de salida, verificación de posesión, rotación de la renovación y rechazo de PC suspendida o revocada: sin hallazgos.

## Finanzas: bitácora

### FI-1. Aplicar o revertir saldo a favor anota solo el primer saldo (Baja)
- **Dónde:** `M/Finanzas/Finanzas.Aplicacion/SaldosFavor.cs:209` y `:259`.
- **Qué pasa:** cuando el movimiento toca varios saldos, la entrada queda ligada a uno solo y sin saldo anterior y nuevo; los demás no tienen rastro propio en bitácora (sí en el libro y en el evento). Lo mismo ocurre con los saldos que consume la reversa de un abono (`Abonos.cs:429`).
- **Corrección:** una entrada por saldo movido, con valor anterior y nuevo.
- **Programable sin decisión:** sí.

### FI-2. La reducción de adeudo por devolución no deja bitácora en FIN (Baja)
- **Dónde:** `Finanzas.Aplicacion/Credito.cs`, `ReducirSaldoDeDocumentoAsync` (desde `:237`); la cancelación sí la deja (`:349`).
- **Corrección:** registrar `fin_documento_cobrar` / `devolucion` con saldo anterior y nuevo y el origen.
- **Programable sin decisión:** sí. SPEC-FIN-001 §5.1 no la lista expresamente; es BR-CORE-003.

### FI-3. Un cliente que falla detiene el aviso de vencidos de los siguientes (Baja)
- **Dónde:** `Finanzas.Aplicacion/Tareas.cs`, `AvisarClientesVencidosAsync`.
- **Corrección:** aislar el fallo por cliente, contarlo y reportarlo en la ejecución de la tarea.
- **Programable sin decisión:** sí.

## Reposición y compra

### RP-1. La bitácora del alta de umbrales usa el identificador del producto (Baja)
- **Dónde:** `M/Inventarios/Inventarios.Aplicacion/Reposicion.cs:175` usa `actual?.Id ?? concepto`; la fila nueva es `filaId` (`:156`).
- **Qué pasa:** el alta y los cambios posteriores quedan bajo entidades distintas.
- **Corrección:** usar `filaId`.
- **Programable sin decisión:** sí.

### RP-2. El resurtido no excluye almacenes inactivos (Baja)
- **Dónde:** `Reposicion.cs`, `BuscarResurtidoAsync` (la consulta no mira `inv_almacen.activo`).
- **Corrección:** filtrar por almacén activo.
- **Programable sin decisión:** no: confirmar que SPEC-INV-002 lo quiere así.

En recepción de compra, devolución a proveedor y sugerencia de compra no se vieron defectos: compra bloqueada primero, huella de repetición, topes medidos bajo bloqueo y empresa y sucursal de la sesión.

## Instalador: cifrado y confianza

### IN-1. La autoridad local no restringe los nombres que puede certificar (Media)
- **Dónde:** `I/linux/instalar.sh:393-394`; `I/windows/instalar.ps1:360-364`.
- **Qué pasa:** las PC la instalan como raíz de confianza de la máquina, válida diez años y sin restricción de nombres, así que la confianza concedida es más amplia que la aplicación de la sucursal. La llave sí está protegida en el servidor.
- **Corrección:** agregar restricciones de nombre a la autoridad (los de `--direccion` o un sufijo y rangos locales) y prever cómo cambian las direcciones.
- **Programable sin decisión:** no: requiere enmienda a ADR-016 o SPEC-INS-001, y las instalaciones existentes tendrían que volver a distribuir confianza.

### IN-2. El certificado del servidor solo se renueva si alguien vuelve a correr el instalador (Media)
- **Dónde:** `I/linux/instalar.sh:398-401`; `I/windows/instalar.ps1:369-376`. No se encontró aviso de vencimiento en el anfitrión ni en `I/LEEME.md`.
- **Qué pasa:** vence a los 730 días; sin una corrida dentro de los últimos 30, las PC dejan de poder abrir la aplicación con confianza.
- **Corrección:** aviso de vencimiento visible y tarea programada de renovación, o al menos el procedimiento en el LEEME.
- **Programable sin decisión:** el texto del LEEME sí; la tarea o el aviso, no.

### IN-3. En Linux se comprueba un certificado y se instala el archivo completo (Baja)
- **Dónde:** `I/linux/confiar-pc.sh` (comprobaciones con `openssl x509` y después `install` de `$ARCHIVO`). La versión de Windows instala solo el certificado que leyó.
- **Corrección:** instalar la salida de `openssl x509` del certificado verificado y rechazar archivos con más de uno.
- **Programable sin decisión:** sí.

El cifrado de respaldos (cifrar y autenticar, clave aleatoria de 256 bits, etiqueta comprobada antes de leer) y los permisos de la carpeta de secretos: sin hallazgos en Linux (`I/linux/lib/cifrado.sh`) ni en `Proteger-Ruta` de Windows.

## Lo que no se revisó
- `I/windows/lib/cifrado.ps1`, restauración completa e instalación de MySQL.
- `Compras.cs`, `Correcciones.cs` y `ProductosProveedor.cs` de COM, salvo las llamadas a INV.
- Contratos de CORE, TER, CAT, AUT, POS y FIS consumidos por otros módulos: solo se miraron los opcionales de INV y FIN.
- Bitácora automática de SYN contra la base y asignación de líneas de `Abonos.cs` previas a la línea 150.
