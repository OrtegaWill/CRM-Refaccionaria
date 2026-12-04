# Auditoría de Inventarios y Compras (2026-12-04)

Revisor, solo lectura, sobre la rama de la tanda E1b (`7a0f0731`). Nada se compiló ni ejecutó: los hallazgos salen de leer el código y la especificación.
Rutas relativas a `refaccionarias-platform/src/backend/Modulos`.

## Hallazgos

### 1. Alta: la devolución a proveedor sí ofrece existencia negativa
- **Dónde:** `Compras/Compras.Aplicacion/Devoluciones.cs:199` y `:282`; `Inventarios/Inventarios.Aplicacion/Libro.cs:51` y `:414-429`.
- **Escenario:** con `inv.negativo_permitido` encendido, se devuelve más de lo disponible. La salida por contrato deja `PermiteNegativo` en verdadero, INV pide autorización mediante excepción y `TraducirAsync`, que solo mira el error devuelto, no interviene. Resultado: 428 en lugar de 422 `com.devolucion.sin_existencia` y, si se aprueba, la devolución deja existencia negativa.
- **Contra:** SPEC-COM-001 («COM nunca ofrece la autorización de negativo en una devolución»), BR-INV-006. No se vio prueba de Compras con el parámetro encendido.

### 2. Alta: la compensación de salida toma piezas reservadas
- **Dónde:** `Inventarios/Inventarios.Aplicacion/ContratosEnProceso.cs:225-226`.
- **Escenario:** existencia 5, reservado 5 (de un cliente). Se corrige a la baja la recepción en 5. La compensación valida existencia y no disponible: queda existencia 0 y reservado 5, sin permiso ni registro de excepción. La reserva queda sin respaldo.
- **Contra:** BR-INV-004 y 006. SPEC-INV-001 solo dice «si deja el saldo bajo cero»; conviene que el coordinador precise la regla.

### 3. Alta: dos conteos cerrados del mismo producto aplican la diferencia dos veces
- **Dónde:** `Inventarios/Inventarios.Aplicacion/Conteos.cs:264` (solo excluye conteos `abierto`) y `:589-612` (autoriza la diferencia guardada).
- **Escenario:** conteo A cerrado con +2, sin autorizar. Se abre, captura y cierra el conteo B del mismo producto: también +2. Se autorizan ambos: la existencia queda 2 piezas arriba de lo real. Lo mismo si entre el cierre y la autorización se corrige con un ajuste manual.
- **Contra:** BR-INV-002 y 005. La especificación solo prohíbe dos conteos abiertos: requiere decisión.

### 4. Media: la captura puede meter un producto en dos conteos abiertos
- **Dónde:** `Conteos.cs:394` (consulta sin bloqueo del almacén; la apertura sí lo bloquea en `:198`).
- **Escenario:** dos conteos abiertos del mismo almacén capturan a la vez un producto que ninguno tenía en su foto. Ambos pasan la comprobación y lo agregan. Después, dos diferencias sobre las mismas piezas (efecto del hallazgo 3).
- **Contra:** SPEC-INV-002 §7.

### 5. Media: se puede aprobar el propio ajuste o conteo a través del 428
- **Dónde:** `Ajustes.cs:291` y `:309-317`; `Conteos.cs:597` y `:612`; `Core/Core.Aplicacion/Transversales/Autorizaciones.cs:454`.
- **Escenario:** B, con límite insuficiente, autoriza un ajuste que pidió A, o un conteo que capturó A. La solicitud de autorización queda a nombre de B, así que A puede aprobarla si tiene el permiso: CORE solo compara aprobador con solicitante de la autorización. A termina aprobando lo propio con la autoautorización apagada.
- **Contra:** BR-CORE-004 y 011; SPEC-INV-002 §7 (quien cuenta no autoriza sus diferencias).

### 6. Baja: el motivo escrito al autorizar un conteo no queda amarrado
- **Dónde:** `Conteos.cs:612` (el documento lleva líneas y diferencias, no `motivo`); igual en `Ajustes.cs:309`.
- **Escenario:** el aprobador ve un motivo; al reenviar con la autorización se manda otro texto, se acepta y es el que queda en el ajuste y en la bitácora.
- **Contra:** BR-CORE-004. Es distinto del caso de movimiento manual ya anotado.

### 7. Baja: línea repetida al recibir un traspaso termina en error de base
- **Dónde:** `Traspasos.cs:460-468`.
- **Escenario:** la misma `lineaId` viene dos veces y juntas exceden lo enviado. Cada una se compara contra el acumulado previo; solo detiene la restricción `ck_inv_traspaso_linea_recibido_acumulado`. No se corrompe el saldo, pero sale un error interno en lugar del 422.

## Observación de diseño (el código sigue la especificación)
Al cerrar un conteo, la diferencia es contado menos existencia al cierre. Una venta posterior a la captura y anterior al cierre aparece como sobrante.

## Revisado sin hallazgos
Libro de movimientos sin edición ni borrado en lo leído; saldo modificado solo por el libro, reservas y traspasos; orden de bloqueos y aislamiento `READ COMMITTED`; consultas por empresa y sucursal; idempotencia por origen; topes de recepción, corrección y devolución con la compra bloqueada.

## Sin revisar
Apertura por CSV, reposición, liberación manual y tareas, a fondo; compra (alta, cambio, cancelación y cierre) a fondo; productos por proveedor; consultas para reportes; pruebas y mutaciones.
