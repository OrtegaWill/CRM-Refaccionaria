# IT-304 — Revisión (inventario, concurrencia e idempotencia; DEC-170), ciclo 1 de 2

**Veredicto: PASA.** HEAD revisado: `5dfe13e8` (actualizado con `origin/main` en `65278369`).

- Reserva: PASA. Los 8 archivos están en el módulo INV, sus pruebas y la ficha. No hay migraciones.
- H-1: PASA. `Traspasos.cs:599-609` bloquea solo cuando hay diferencia y `Libro.cs:143-146` no hace nada si no hay pares. `TraspasosPruebas.cs:131` revisa la respuesta 200, `cerrado`, `ajusteId` nulo, sin ajuste, tránsito en 0 y un `inv.traspaso.cerrado`.
- H-2: PASA. `Reservas.cs:166-170` publica `inv.reserva.consumida` con el mismo `registro.EventoAsync`, dentro de la transacción exigida (`Reservas.cs:43`). Repetir la reducción sale por `Reservas.cs:131-134` y no vuelve a publicar. `ReservasDeContratosPruebas.cs:132` revisa el cuerpo con pendiente 0 y que el evento sea uno solo.
- H-3: PASA. `Reservas.cs:214-230` compara contra `Libro.Existe` (`Libro.cs:405`): producto, almacén, cantidad, sentido y compensación. La repetición legítima, con los mismos datos, devuelve `YaExistia` y no mueve existencia (`ReservasYNegativosPruebas.cs:180`). Fuera de INV, ningún código de producción llama hoy a `ConsumirReservaAsync`; TAL y VEN solo lo usan en `ConjuntoCompletoDeCajaCarteraEInventarioPruebas.cs:190`, con un origen nuevo, y eso no cambia.
- Aislamiento y bloqueo: sin cambios. El `UPDATE` conserva `empresa_id` y `sucursal_id`, y en `ConsumirReserva` el bloqueo de saldo sigue antes de buscar lo ya registrado.
- Pruebas locales, filtradas y con candados, contra el MySQL compartido: `ReservasDeContratos`, `ReservasYNegativos` y la nueva de traspasos dan 20 de 20. Compila en Release sin avisos.
- Mutaciones (2, en una copia propia):
  - M1, no publicar al reducir: muere (`Expected 1, Actual 0`).
  - M2, bloquear sin pares y sin la defensa: muere (500 en lugar de 200).
  - La de aceptar la repetición con otros datos la reporta el programador y aquí no se repitió.
- **Menor, pendiente de decisión del coordinador (no bloquea):** repetir `ConsumirReserva` con **otra** reserva del mismo producto, almacén y cantidad devuelve el movimiento existente. La reserva B queda activa y quien llama cree que surtió. Pasa porque `inv_movimiento` no guarda la reserva. Cerrarlo requiere una columna o una decisión, y la ficha prohíbe migraciones. Está documentado en `Inventarios/LEEME.md:70`. La prueba de «otra reserva» solo cubre una reserva de otro producto.
- No verificado aquí: toda la carpeta de Inventarios, Arquitectura y formato. Quedan para la CI (`gh pr checks`); todavía no hay PR.
- Limpieza: sin procesos ni contenedores propios.
