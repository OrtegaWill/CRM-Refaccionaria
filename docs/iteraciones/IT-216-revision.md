# IT-216 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA** (revisión estática de `86748db6`, solo lectura y sin compilar).

- **Reserva:** los 6 archivos del cambio están en la reserva, con la ampliación al LEEME de CRM.
- **H5 / DEC-209, Seguimiento:** `Crm.Aplicacion/HistorialDeSeguimiento.cs:29-40` toma la sucursal de la sesión y filtra `sucursal_id` en las dos ramas, en el total y en la lista; si la empresa pedida no es la de la sesión, devuelve vacío. El único llamador de producto (`Terceros.Aplicacion/Unidades.cs:696`) pasa la empresa de la sesión. SQL parametrizado; sin migración (la columna existe en ambas tablas).
- **H5 / DEC-209, Crédito:** queda escrito que es de empresa en SPEC-FIN-001 §5.1 y en el LEEME de CRM; FIN sin cambio de código, y su consulta filtra empresa y tercero.
- **Especificación:** SPEC-CRM-001 §6.1 punto 9 y P16 coinciden con el código.
- **Prueba:** `Pruebas/Integracion/Crm/TareasPruebas.cs:408-436` crea interacción y tarea en dos sucursales y exige total 2 y solo textos propios en cada una, con límite de tiempo.
- **Mutación «quitar el filtro de sucursal»:** por lectura, la prueba la detecta (total 4; también si se quita de una sola rama, total 3). No la corrí; el programador la reporta muerta.
- **Bloqueantes:** ninguno.
- **Menor (anterior al cambio):** SPEC-FIN-001 §5.1 admite también `fin.abono.registrar` para la sección «Crédito» y `Finanzas.Aplicacion/Consultas.cs` solo declara `CreditoAdministrar`.
- **No verificado:** compilación, ejecución de pruebas (reportadas: CRM 30/30, Arquitectura 349/349), mutación y CI (sin push ni PR). Nada se fusiona sin CI en verde.
- Limpieza: sin procesos ni contenedores propios.
