# IT-191 — Revisión (ciclo 1 de 2)

**Veredicto: PASA.** HEAD revisado `2b6f425d` (al día con `origin/main`). Solo lectura, sin compilar ni probar.

- Reserva: 4 archivos, todos reservados; sin código de producto.
- Rutas relativas a `src/backend/Pruebas/Integracion/`.
- CP-POS-01 (AC-POS-01), `Caja/CobroPruebas.cs:255`: sin turno, 422 `BR-POS-001` y sin pago. Verifica el caso.
- CP-POS-02 (AC-POS-02), `Caja/CajaPruebas.cs:360`: 5,000 esperado, 4,950 declarado, -50.00; sobre tolerancia 20 pide autorización y el turno no cierra. Literales propios.
- CP-POS-03 (AC-POS-03), `Caja/CobroPruebas.cs:208`: tarjeta sin referencia, 422 `BR-POS-002`; los conteos finales confirman que no se registró.
- CP-VEN-05 (AC-VEN-05), `Caja/CobroPruebas.cs:388`: "Muelle delantero 3 hojas", se renombra; venta y reimpresión (copia) conservan el nombre.
- Anticipo por rol, `Ventas/ReembolsoDeAnticipoPorRolPruebas.cs`: Gerente y Supervisor autorizan; efectivo en el turno, saldo 0, autorización usada por quien aprobó; sin permiso, 403 y no sale dinero.

**Bloqueantes:** ninguno.

**Menores**
- `Ventas/ReembolsoDeAnticipoPorRolPruebas.cs:122`: el 403 no comprueba el código de error.
- `Ventas/ReembolsoDeAnticipoPorRolPruebas.cs:124`: `!= Created` aceptaría cualquier otro estado, incluso 500; el dinero sí queda comprobado.
- La ficha dice "sin push ni PR", pero existe el PR 120.

**Mutación (quitar `ven.anticipo.autorizar` al Supervisor):** no repetida (sin compilar). El programador reporta que muere con 403; por lectura es coherente (`Modulos/Ventas/Ventas.Contratos/DeclaracionVentas.cs:99` y copia del rol de origen).

**No verificado:** compilación y pruebas. CI del PR 120 pendiente al revisar (solo "Detección de secretos" en verde); no fusionar sin Linux y Windows en verde.

Pendiente del coordinador: `matriz-trazabilidad.md`.

Limpieza: sin procesos ni contenedores propios.
