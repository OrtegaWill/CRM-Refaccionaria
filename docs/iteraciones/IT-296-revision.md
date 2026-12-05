# IT-296 — Revisión (caja, DEC-170; cubre la acotada)

- **Veredicto: PASA.** Ciclo 1 de 2. Commits 8c6a29bf y adcc0f72.
- **Reserva:** PASA. Diff contra main: `ventas/dialogos-venta.ts`, `ventas/turno-dialogos.ts`, sus dos spec y la ficha. `main` no tocó esos archivos desde 4ccccadd.
- **B1:** PASA. `dialogos-venta.ts:93-126`: `buscar` devuelve lo pintado o `null`; `elegirPrimero` elige solo de ese retorno y no elige si el texto cambió. Cuatro pruebas en `dialogos-venta.spec.ts` (a tiempo, Enter repetido, búsqueda nueva salida, texto cambiado sin búsqueda nueva).
- **D1:** PASA. `turno-dialogos.ts:519-524`: solo ante 409 `pos.arqueo.ya_registrado` (servidor `Cortes.cs:154-159`, el identificador ya existe) renueva `arqueoId`, conserva la captura y avisa que el anterior quedó y el cambio no. No envía nada por sí solo: el segundo arqueo exige pulsar otra vez, con un aviso explícito (FR-POS-007 permite repetir). Envío concurrente bloqueado por `guardando`. `IntentoLogico` (clave de idempotencia) y la sonda de H8 sin cambios: el diff solo agrega la rama `else if` y dos constantes. Reintento con el mismo cuerpo sigue reutilizando clave e identificador (rama `ok` sin cambios).
- **Prueba D1** (`turno-dialogos.spec.ts`): verifica el mismo `arqueoId` en el reenvío corregido, el aviso, la captura conservada, `arqueoId` y `Idempotency-Key` nuevos y el registro final. Usa literal propio del código de error.
- **Pruebas filtradas** (`ng test` de `ventas/dialogos-venta`, `ventas/turno*`, `ventas/*cliente*`): 3 archivos en verde.
- **Mutaciones (3, todas mueren limpias):**
  - M1 `dialogos-venta.ts` como en 4ccccadd: mueren 3 de 4 pruebas de B1.
  - M2 sin `if (this.texto() !== q) return;`: muere «si se sigue escribiendo antes de que salga otra búsqueda».
  - M3 sin renovar `arqueoId` en la rama 409: muere la prueba de D1.
- **Seguridad:** sin cambios de permisos, aislamiento ni datos sensibles; solo interfaz. Sin secretos ni datos reales.
- **Menores:** ninguno.
- **No verificado:** lint, formato, build y batería completa: los corre la CI (servidor con carga mayor a 8).
- Limpieza: sin procesos ni contenedores propios. Copia `/tmp/claude-0/rev-296` borrada. Los `ng test` de compras, inventarios e IT-294 en curso no son míos.
