# IT-200 — Segunda revisión (DEC-170)

**Veredicto: PASA.** Revisión de solo lectura sobre `d905f05d` (sin compilar ni correr pruebas), contra SPEC-TER-001 §14.

## Comprobado
- **Entre empresas:** todas las lecturas y escrituras de la importación filtran `empresa_id` de la sesión (`PlanDeImportacion.cs:129,333,344,369,413,662,695`; `AplicadorDeImportacion.cs:72,129,156,185,198`); la huella exige una simulación de la misma empresa (`Importaciones.cs:114`); lista y moneda se resuelven por empresa (`ListasPorClave.cs`, `MonedasPorClave.cs`, que admite las generales). La cola aplica con la empresa y sucursal guardadas en la carga (`Importaciones.cs:286-299`).
- **Permisos:** `ter.tercero.importar` con alcance de empresa y solo en AE; `crear` y `editar` siempre; `condiciones` si alguna columna de condiciones trae valor (`Importaciones.cs:79-95`), antes de registrar nada, también al aplicar. El crédito está fuera de §14 y no se importa.
- **Aplicar lo simulado:** la huella SHA-256 ata el archivo; al aplicar se revalida contra los datos del momento, también en la cola (`Importaciones.cs:121,319`); todo o nada.
- **Duplicados por carrera o reintento:** `clave_externa` obligatoria y única por empresa (`0002:5`), `FOR UPDATE` sobre las fichas existentes (`PlanDeImportacion.cs:125-134`), llave repetida convertida en error de fila y reversión (`AplicadorDeImportacion.cs:39-44`); `id` repetido da 422; reaplicar el mismo archivo cuenta `filasSinCambio`.
- **Cola:** se cierra solo desde `procesando`; el contenido se borra al aplicar o fallar (`Importaciones.cs:243,254`); tres intentos y luego `fallida`.
- **Datos personales:** los mensajes de error no interpolan valores de la fila; el detalle de un fallo inesperado guarda solo el tipo de excepción (`Importaciones.cs:350`); el contenido no va a registros.

## Menores (no bloquean)
1. `Importaciones.cs:181-188`: si algo falla después de `ConcluirAsync` (p. ej. en `LeerAsync`), `FallarAsync` va por otra conexión contra la fila que la transacción principal tiene bloqueada: espera hasta el tiempo de bloqueo. Nada queda aplicado y la carga se cierra luego por `CerrarInterrumpidasAsync`.
2. `ProcesarSiguienteAsync` toma la carga sin bloqueo: con dos instancias del servidor podrían aplicar la misma a la vez. Las llaves únicas evitan duplicados; en sucursal hay una sola instancia.
3. Pruebas débiles: ninguna prueba usa la huella de una simulación de otra empresa (la de `IMP_7` no coincide con ningún archivo), así que quitar `empresa_id` de `Importaciones.cs:114` no muere; tampoco hay prueba de concurrencia (casos 7 y 15, ya pendientes en la ficha).

## PUT de condiciones sin comprobar `monedaId` (observado, anterior a IT-200)
`Condiciones.cs:143-157` confía en la llave foránea a `core_moneda(id)`, que no distingue empresa ni estado: una empresa puede guardar la moneda propia de otra empresa, o una inactiva, y la respuesta 200 o 422 revela si un identificador existe (poco aprovechable: es un UUID). No viene de IT-200: la importación valida bien por clave. **No bloquea IT-200**, pero es un defecto de aislamiento (regla dura 4) que debe corregirse antes de que COM use `moneda_id` de las condiciones: validar con CORE por empresa y activa, como hace la lista con `IListasPrecio.ExisteActivaAsync`. El `UPDATE` de la línea 151 tampoco filtra `empresa_id` (el tercero ya se leyó por empresa).
