# Huecos de POS (auditoría por lectura, 2026-12-03)

Nada se compiló ni ejecutó.

| Hueco | Dónde queda |
|---|---|
| Comprobante de anticipo | IT-100 |
| Recibir, consultar y devolver anticipos en pantalla | IT-101 |
| Comprobante de reembolso en pantalla | IT-101, encargo 2 |
| Aplicar anticipo al cobrar; historial del tercero; anticipos al cancelar o devolver | IT-102 |
| `anticiposAAplicar` y documentos por origen; cobro de taller (FR-POS-011) | IT-086 |
| Reimprimir o consultar abonos anteriores (FR-POS-005) | sin iteración |
| Atajos de cotizar, facturar y consultar precio (FR-POS-009) | sin iteración; pregunta 6 |
| `Pos.Contratos.ITurnos` (SPEC-POS-001 §11) no existe y nadie lo usa | precisión |
| Casos CP-POS-50 a 55 y AC-POS-01/03 sin rastro por identificador | verificar en el cierre |
| Leyendas y datos del encabezado del comprobante (N10) | espera dato del negocio |
| Cajón e impresora directa (DEC-136) | espera el equipo |

## Preguntas para el dueño (recomendación; ningún valor fijado)

1. ¿Quien cobra puede recibir y aplicar anticipos? Recomendación: sí.
2. ¿Quién autoriza devolver un anticipo? Hoy solo el Administrador de empresa; recomendación: también supervisor y gerente.
3. ¿Retención por desistimiento? Recomendación: no; lo no devuelto queda como saldo.
4. Motivos, formas de pago reales y tolerancia de caja: los da el negocio.
5. Nombre comercial, leyendas, pie, datos fiscales y logotipo del comprobante.
6. Atajos: recomendación F4 para consultar precio; cotizar y facturar, fuera de las teclas reservadas. **Respondida (2026-12-04, D-16): sí a la recomendación, DEC-194.**
7. Modelos y conexión de impresora, lector y cajón.
8. Aviso de la factura global por plazo: usa el mismo parámetro que las horas sin timbrar de la cola (`fis.alerta_cola_horas`). Recomendación: dejarlo así en la primera entrega y separarlo cuando el contador fije el plazo.
9. Navegador sin espacio para el diario de cobros: hoy avisa y permite cobrar (si se pierde la respuesta, al recargar no se sabrá si quedó registrado). ¿Se deja así o se bloquea el cobro? Recomendación: bloquear efectivo y dinero hasta liberar espacio, porque es un caso raro y el riesgo es cobrar dos veces. **Respondida (2026-12-04): D-03: se bloquea el cobro en efectivo y dinero cuando el navegador no tenga espacio, DEC-195.**
10. La pantalla de anticipos y la facturación vienen apagadas en el paquete de producción. Recomendación: encender `anticipos` después de la demostración de cierre, y `fis` hasta tener PAC.
11. `Pos.Contratos.ITurnos` está en SPEC-POS-001 §11 pero no existe: nadie lo consume todavía y la especificación no fija sus métodos. Recomendación: construirlo cuando un módulo lo necesite y anotarlo así en la especificación. **Respondida (2026-12-04, D-33): sí a la recomendación, DEC-194.**
12. `AC-POS-03` significa cosas distintas en `historias-usuario.md` (cambio de 185.76) y en `criterios-aceptacion.md` (pago sin referencia). Recomendación: dejar el de criterios de aceptación y renombrar el otro. **Respondida (2026-12-04, D-28): sí a la recomendación, DEC-194.**
13. Certificado fiscal por vencer: la especificación dice avisar a 30, 15 y 7 días; hoy avisa de forma continua desde el umbral (cubre esas fechas). Recomendación: dejarlo continuo y ajustar el texto de la especificación. **Respondida (2026-12-04, D-29): sí a la recomendación, DEC-194.**
14. Ficha del cliente: la sección «Ventas y devoluciones» crece en costo con el historial; en «público en general» puede ser lenta. Recomendación: medir con volumen y optimizar antes de abrir. **Respondida (2026-12-04, D-34): sí a la recomendación, DEC-194.**
15. Nota de crédito: el contador debe fijar tipo de relación, uso y forma de pago del egreso (sin eso no se emite), y confirmar el egreso de una venta incluida en la factura global.
16. Nota de crédito: la revisión diaria completa de devoluciones crece con el historial; conviene medirla con volumen antes de encender facturación. **Respondida (2026-12-04, D-34): sí a la recomendación, DEC-194.**
17. Facturación: «sustituir» pide autorización cuando el total pasa el límite de cancelación del rol (la especificación solo lo decía de «cancelar»). Aprobado por delegación; confirmar.
18. Ficha del cliente con un módulo deshabilitado: CP-TER-52, US-TER-004 y UC-TER-04 piden la sección «solo de lectura»; SPEC-TER-001 (líneas 111 y 162) dice que «no aporta sección», y así está programado. ¿Cuál vale? (Recomendación: la lectura histórica permanece, como en la arquitectura modular.)
19. Facturación: `verificar` exige la versión del comprobante (la especificación no la pide). Aprobado por delegación; confirmar. **Respondida (2026-12-04, D-30): sí a la recomendación, DEC-194.**
20. Parámetros: un administrador con alcance de empresa puede cambiar valores a nivel organización, que afectan a otras empresas sin valor propio. SPEC-CORE-002 admite el nivel. ¿Debe exigirse alcance de organización? (Recomendación: sí.)
21. `arquitectura-modular.md` §3 dice que TER depende solo de CORE; desde DEC-115 exige CAT. Además, un módulo apagado niega también las lecturas, y el mismo documento dice que la lectura histórica permanece (ver 18).
22. `verificar-datos` dice «PASA» aunque Ventas, Compras, Facturación y otros módulos salgan «no revisados». ¿Debe decir «parcial»? (Recomendación: sí, hasta cubrirlos.) **Respondida (2026-12-04, D-31): sí a la recomendación, DEC-194.**
23. Cotización: ya se puede elegir la unidad del cliente, pero no se obliga (BR-AUT-008) porque ninguna pantalla lleva el vehículo de una búsqueda al mostrador. ¿Se programa ese flujo?
24. La factura no sale en el historial del cliente: Facturación no aporta su sección (PI-COM-01, paso 8). Es programable; queda en fila.
25. «verificar-datos» comprueba reglas que en `reglas-negocio.md` siguen como PROPUESTO (BR-VEN-012, BR-VEN-013, BR-COM-003). Confirmar.
26. Corregir a la baja una recepción puede llevarse piezas reservadas para un cliente. Recomendación: rechazarlo si deja la reserva sin respaldo, salvo autorización registrada. **Respondida (2026-12-04): D-01: se rechaza; para seguir se liberan primero las reservas, DEC-195.**
27. Dos conteos ya cerrados del mismo producto aplican la diferencia dos veces al autorizarse. Recomendación: no permitir cerrar un conteo de un producto que tenga otro cerrado sin autorizar. **Respondida (2026-12-04): D-02: no se abre otro conteo con uno pendiente de autorizar y se rechaza autorizar si otro ya lo ajustó, DEC-195.**
28. Importar clientes y proveedores: borrador en `docs/borradores/importacion-de-terceros.md`, con 16 preguntas y recomendación. Hace falta tu aprobación.
29. Posible hueco antes de cargar datos reales: no se halló implementación de los identificadores fiscales genéricos de DEC-115 punto 8; se verifica.
Verificado: `IIdentificadoresGenericos` (Terceros.Contratos) no tiene ninguna implementación. En fila: IT-143.
30. Una nota de crédito rechazada o descartada no tiene forma de volver a solicitarse (SPEC-FIS-001 §6.1 punto 13 contra §8). Recomendación: una ruta de reintento con permiso, no la repetición automática. **Respondida (2026-12-04): D-14: ruta de reintento con permiso, sin repetición automática, DEC-195.**
31. BR-CORE-007 pide fecha y hora local y versión del esquema; la bandeja de salida guarda el instante en UTC y la versión del contrato del evento. Recomendación: precisar la regla (instante UTC más zona de la sucursal bastan) antes de construir el central. **Respondida (2026-12-04, D-32): sí a la recomendación, DEC-194.**
32. La bitácora muestra costos a quien no tiene permiso de consultar costo. Recomendación: ocultarlos igual que en el historial del concepto. **Respondida (2026-12-04): se ocultan los costos a quien no tenga permiso de consultarlos, DEC-195.**
33. Un archivo adjunto a un cliente o concepto solo se ve en la sucursal que lo subió (aparece con varias sucursales). Recomendación: verlos en toda la empresa, a construir en V1.
34. CP-TER-52 pide que la sección de un módulo deshabilitado quede de solo lectura; SPEC-TER-001 y el código la omiten. Recomendación: corregir el caso de prueba para que siga a la especificación.
35. El cliente «público en general» creado sin sesión (comandos del servidor) queda en bitácora pero sin evento. Recomendación: aceptarlo como excepción anotada, porque las rutas con sesión sí lo publican.
