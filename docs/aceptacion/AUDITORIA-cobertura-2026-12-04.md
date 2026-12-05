# Auditoría de lectura: cobertura que quedó pendiente (IT-238)

- **Fecha:** 2026-12-04, sobre `0c87116d`. Revisión estática: no se compiló, no se corrieron pruebas y no hubo contenedores.
- **Alcance:** lo que «Lo que no se revisó» (`AUDITORIA-resto`) y «Sin revisar o revisado solo por muestreo» (`AUDITORIA-consultas`) dejaron abierto tras IT-198 e IT-199. La lista de `AUDITORIA-seguimiento` quedó cubierta por esas dos, salvo esos restos.
- Los hallazgos de las auditorías anteriores no se repiten ni se comprobó si ya se corrigieron.
- Rutas: `M/` = `refaccionarias-platform/src/backend/Modulos/`; `I/` = `refaccionarias-platform/instalador/`.
- «Programable sí» significa que no necesita decisión de negocio ni enmienda de especificación.

## Resumen

| Id | Gravedad | Área | Programable sin decisión |
|---|---|---|---|
| IN-4 | Media | Instalador, MySQL propio | Sí |
| IN-5 | Baja | Instalador, MySQL existente | Sí |
| CO-1 | Baja | Compras, almacén de la compra | Sí; confirmar el código de error del contrato |
| CO-2 | Baja | Compras, cambio de proveedor | Sí |
| CO-3 | Baja | Compras, identificador de línea repetido | Sí |
| CO-4 | Baja | Compras, bitácora del cambio de compra | Sí |
| CO-5 | Baja | Compras, último costo entre sucursales | No |
| CA-1 | Baja | Catálogo, importación en segundo plano | Sí (opción restrictiva) |
| AU-1 | Baja | Automotriz, carga en segundo plano | Sí |
| FI-4 | Baja | Finanzas, motivo de la reversa de un abono | Sí |

No se vieron fugas entre empresas en lo leído.

## Instalador

### IN-4. Una inicialización de MySQL cortada no se repara al repetir (Media)
- **Dónde:** `I/linux/instalar.sh:342-377`; `I/windows/instalar.ps1:335-366`. La salida con error (`I/linux/lib/comun.sh:226-232`) no deshace la carpeta de datos.
- **Qué pasa:** la cuenta administradora se protege solo en la corrida que creó la carpeta de datos. Si esa corrida se corta entre la inicialización y ese paso, la siguiente da la carpeta por lista y no lo repite: la cuenta queda sin proteger y la instalación no puede terminar por sí sola.
- **Corrección:** dejar una marca de «inicialización sin terminar» que se borre solo tras proteger la cuenta, y con ella repetir el paso o rehacer la carpeta recién creada. Prueba de corte en las pruebas del instalador.
- **Programable sin decisión:** sí.

### IN-5. El permiso de la base no escapa el guion bajo del nombre (Baja)
- **Dónde:** `I/linux/lib/comun.sh:196`; `I/linux/instalar.sh:595`; `I/windows/instalar.ps1:397,630`. El nombre admite guion bajo (`instalar.sh:91`, `instalar.ps1:68`).
- **Qué pasa:** en un permiso a nivel de base, MySQL trata `_` como comodín. En un MySQL compartido, el permiso puede abarcar más bases que la elegida. El nombre por omisión no lleva guion bajo.
- **Corrección:** escapar el nombre en las sentencias de permisos y revisar las instalaciones con guion bajo.
- **Programable sin decisión:** sí.

Sin hallazgos: `I/windows/lib/cifrado.ps1` (etiqueta comprobada antes de leer, formato igual al de Linux); `restaurar.sh` y `restaurar.ps1` (lista cerrada de parámetros, carpeta temporal protegida, solo equipo limpio); descarga de MySQL (suma comprobada también con el archivo entregado a mano).

## Compras

### CO-1. El almacén de la compra se guarda sin validar (Baja)
- **Dónde:** `M/Compras/Compras.Aplicacion/Compras.cs:427` (alta) y `:513` (cambio). La columna no tiene llave foránea (`refaccionarias-platform/database/migrations/com/0001_productos_compras_recepciones_devoluciones.sql:49`).
- **Qué pasa:** sin recepción inmediata, nada comprueba que `almacenId` exista, esté activo y sea de la sucursal. La sugerencia de compra (`Sugerencia.cs`, `PendientesAsync`) asigna lo pendiente a ese almacén, así que puede no descontarse y sugerir de más. La recepción sí valida almacenes.
- **Corrección:** validarlo por el contrato de INV cuando esté disponible.
- **Programable sin decisión:** sí; el contrato no lista el error para el alta (`com.almacen.no_valido` es el de la recepción).

### CO-2. Cambiar el proveedor sin mandar líneas conserva el producto del proveedor anterior (Baja)
- **Dónde:** `Compras.cs:548` y `:551`.
- **Qué pasa:** solo las líneas nuevas se validan contra el proveedor; las conservadas mantienen su `productoProveedorId`.
- **Corrección:** revalidarlas o exigir líneas cuando cambia el proveedor y alguna lo trae.
- **Programable sin decisión:** sí.

### CO-3. Un `lineaId` ya usado no tiene error de negocio (Baja)
- **Dónde:** `Compras.cs:461` (`InsertarLineasAsync`), fuera del manejo de llave repetida que sí cubre el encabezado. No se localizó un manejo general en el anfitrión ni en `Compartido`.
- **Qué pasa:** la operación se revierte, pero como falla no controlada.
- **Corrección:** traducirla a 422 o 409 y probarla. Revisar las líneas de recepción y devolución, que no se comprobaron en esto.
- **Programable sin decisión:** sí.

### CO-4. La bitácora del cambio de compra no refleja cantidades ni costos (Baja)
- **Dónde:** `Compras.cs:584-586`.
- **Qué pasa:** guarda proveedor, documento, almacén y número de líneas. Un cambio de costo o cantidad solo queda en el evento.
- **Corrección:** anotar importe total y líneas cambiadas, con los campos de costo ocultos según el mecanismo de IT-158.
- **Programable sin decisión:** sí (BR-CORE-003).

### CO-5. El último costo del producto por proveedor mira toda la empresa (Baja)
- **Dónde:** `ProductosProveedor.cs:36-37`; el historial de costos, en cambio, filtra la sucursal (`CostosHistorial.cs`).
- **Qué pasa:** el permiso de costo se evalúa en la sucursal de la sesión y el dato puede venir de otra. Mismo tipo que H1 y H5 de `AUDITORIA-consultas`; efecto desde V1.
- **Programable sin decisión:** no: SPEC-COM-001 no dice el alcance.

Corrección de recepciones e historial de costos: sin hallazgos (compra bloqueada primero, topes, autorización ligada a la corrección, empresa y sucursal de la sesión).

## Procesos en segundo plano

### CA-1. La importación de catálogo en cola no vuelve a comprobar permisos al aplicar (Baja)
- **Dónde:** `M/Catalogo/Catalogo.Aplicacion/Comun.cs:105`; `Importaciones.cs:684`.
- **Qué pasa:** el permiso se exige al encolar; al aplicar se dan todos por concedidos, aunque quien la pidió ya los haya perdido.
- **Corrección:** evaluar los permisos vigentes del autor, como hace la exportación de reportes, y cerrar como fallida si faltan.
- **Programable sin decisión:** sí, la opción restrictiva; confirmarla en el plan.

### AU-1. Un avance que no cuadra con los lotes deja el proceso girando sin espera (Baja)
- **Dónde:** `M/Automotriz/Automotriz.Aplicacion/CargaEnSegundoPlano.cs:119` y `:218`; ciclo en `Automotriz.Api/ProcesadorDeVersiones.cs`.
- **Qué pasa:** si el avance guardado no coincide con la frontera de un lote (por ejemplo, cambia el tamaño de lote con una carga a medias), se devuelve «detener» sin contar intento; la versión sigue «cargando» y se retoma de inmediato, sin fin, y detiene la cola.
- **Corrección:** distinguir «otro procesador la lleva» de «frontera no válida»; en el segundo caso contar el intento o dejarla `incompleta`. Prueba con límite de tiempo.
- **Programable sin decisión:** sí.

## Finanzas

### FI-4. La reversa de un abono acepta un motivo de cualquier tipo (Baja)
- **Dónde:** `M/Finanzas/Finanzas.Aplicacion/Abonos.cs:291`; Caja pasa el motivo sin comprobar el tipo.
- **Qué pasa:** SPEC-FIN-001 pide un motivo de tipo `reversaAbono`, que ya está declarado (`Finanzas.Api/TiposDeMotivoDeFinanzas.cs:10`); el código solo comprueba que esté activo.
- **Corrección:** usar `ExisteActivoDeTipoAsync` y ajustar las pruebas. Sin motivos de ese tipo capturados no habrá reversas (no hay semilla).
- **Programable sin decisión:** sí.

El reparto y la validación de las líneas de `Abonos.cs` anteriores a la línea 150: sin otros hallazgos.

## SQL de reportes, sentencia por sentencia

Se leyeron las consultas de VEN (tres archivos), POS, INV, FIN y CORE. Todas filtran la empresa y las sucursales del alcance (las de autorizaciones por identificador, la de la sesión), las uniones parten de una fila ya filtrada, el alcance propio se aplica en las cifras, el costo se omite sin permiso y los turnos abiertos salen sin cifras de corte. Sin hallazgos nuevos. Observación, no defecto: en cartera, el límite y el saldo a favor son de toda la empresa (`ConsultasCarteraParaReportes.cs:32-33`), mismo asunto que H5.

## Lo que sigue sin revisar

- Contratos de CORE, TER, CAT, AUT, POS y FIS consumidos por otros módulos.
- Bitácora automática de SYN contra la base.
- `M/Automotriz/.../CargaDePaquete.cs` (validación y aplicación del paquete) y `Versiones.cs`.
- Armado de reportes y archivos dentro de REP (las condiciones se vieron en IT-198), y su rendimiento con volumen.
- `Compras/Recepciones.cs` y `Devoluciones.cs` a fondo (IT-199 los dio sin hallazgos; no se releyeron).
- Instalador: `instalar.sh` e `instalar.ps1` completos, `respaldo`, `desinstalar` y `confiar-pc`. Nada se ejecutó: IN-4 e IN-5 salen de la lectura.
