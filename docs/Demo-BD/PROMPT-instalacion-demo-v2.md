# Encargo: instalación de pruebas y demostración con datos DEMO (versión 2, lista para ejecutar)

Sustituye en la práctica a `generacion base de datos de pruebas.md` (se conserva como borrador original de Ortega).
Estado: **EN EJECUCIÓN desde 2026-12-08** por orden de Ortega («solo procede con el demo_bd»). Decisiones: DEC-251.

## 1. Qué se entrega
Un paquete descargable «INSTALACIÓN DE PRUEBAS / DEMOSTRACIÓN» de una sucursal, con la última versión funcional del
sistema y una base de datos ficticia precargada, restaurable y validada, para instalarlo, entrar y recorrer la
operación de una refaccionaria sin capturar nada a mano. Es **independiente** del instalador y de la base de producción.

## 2. Decisiones de Ortega que rigen (DEC-251)
1. Datos **ficticios** marcados como **DEMO**: excepción acotada a «no inventar precios, existencias ni compatibilidades».
   Todo precio, existencia y compatibilidad lleva la marca visible «DEMO, no usar en operación».
2. **Contraseñas aleatorias** generadas al instalar, mostradas una sola vez al terminar; nunca guardadas en claro ni en el repo.
3. **El paquete va fuera del repositorio** (repo público, DEC-126): artefacto de release o carpeta privada. En el repo solo
   el código del generador, los guiones y la documentación sin secretos.
4. Nada del cliente real (DEC-128): ni nombres, ni montos, ni catálogo, ni contactos.
5. **Autorización de equipos:** Ortega suspendió su cambio y ordenó proceder con la demo. La activación de PC del generador y de la
   instalación usa el **mecanismo vigente** (`docs/propuestas/autorizacion-de-dispositivos-como-funciona-hoy-2026-12-08.md`). Si el
   mecanismo cambia después, se ajusta el paso de activación. No se modifica nada de la autorización en esta tarea.

## 3. Reglas que no se rompen
- Especificación aprobada y ficha antes de programar (DEC-032); el coordinador no escribe código; reservas exclusivas.
- Cero cambios de código productivo solo para facilitar el generador. Si algo falta (p. ej. reloj inyectable en el
  generador), se documenta y se decide con Ortega.
- Los datos transaccionales se generan **por los flujos reales** (aplicación o API con sesión, idempotencia, eventos, bitácora),
  nunca insertando en tablas de operación. Catálogos y datos maestros pueden cargarse por rutas reales o guiones controlados.
- Una venta descuenta inventario, genera su pago y afecta la caja; el saldo sale de movimientos (BR-INV-001/002).
- Fiscal: **sin timbrado real.** PAC falso del repositorio, RFC genéricos de prueba, sin llaves ni certificados reales.
- Sin credenciales compartidas inseguras; sin secretos productivos; el instalador de pruebas **no puede** apuntar a una base
  productiva (verificación al inicio y nombre de base con prefijo `demo_`).
- Nada de módulos inexistentes: se documenta lo parcial y no se simula.
- Lo no ejecutado no se marca aprobado.

## 4. Volumen propuesto (pendiente de confirmación de Ortega: llegó «[cifras]»)
| Concepto | Propuesta |
|---|---|
| Empresa / sucursal / caja | 1 / 1 (Matriz, S1) / 2 |
| Usuarios (roles distintos) | 8: administrador, gerente, 2 cajeros, vendedor, almacén, comprador, administrativo (+1 inactivo) |
| Productos | 600 (12 categorías; con agotados, bajo mínimo, inactivos y alto valor) |
| Proveedores / clientes | 8 / 40 (público en general, frecuentes, talleres, empresas, crédito, inactivos) |
| Historial | 75 días: unas 900 ventas, 40 compras con recepciones parciales, 60 devoluciones o cancelaciones, ajustes y mermas |
| Caja | un turno por día y caja, con retiros, arqueos y algunas diferencias |
Se ajusta cuando Ortega confirme o cambie las cifras.

## 5. Plan por iteraciones (cada una con su ficha y reservas)
| It. | Contenido | Agente | Revisión |
|---|---|---|---|
| **D0** | Inventario funcional real (módulos, catálogos, parámetros, rutas, estados implementados vs documentados) y especificación del paquete | Opus (planeación) | revisor |
| **D1** | Generador reproducible de configuración, catálogos y datos maestros (empresa, sucursal, usuarios y permisos, productos, proveedores, clientes) por rutas reales; idempotente, con registro de errores y validación | programador-1 | revisor |
| **D2** | Historial de 75 días por los flujos reales con reloj inyectado, reglas de consistencia (§7), escenarios especiales | programador-1 | revisor Opus (dinero e inventario) |
| **D3** | Variante del instalador de demostración: verificaciones, restauración de la base, advertencias visibles, registro, protección contra producción | programador-2 | revisor |
| **D4** | Validación integral en entorno limpio (Docker en Linux; Windows con el job de la CI), reporte y documentación | revisor + coordinador | aprobador |
Dependencias: D0 → D1 → D2 → D4; D3 en paralelo con D1 y D2 tras D0. Archivos reservados y contratos congelados en la ficha de D0.

### Punto técnico a resolver en D0 (reloj)
El historial de 75 días usa fechas pasadas y los flujos reales ponen la fecha actual. D0 debe confirmar si existe un reloj
inyectable (`IReloj`) utilizable por un anfitrión de generación sin tocar producción. Si no existe, se decide con Ortega
antes de D2 (no se inserta por SQL).

## 6. Estructura del paquete (fuera del repo) y documentos
`instalacion-demo/`: `instalador/`, `aplicacion/`, `base-de-datos/` (respaldo, guiones, migraciones), `configuracion/`,
`validacion/`, `registros/`, `documentacion/`.
Documentos (en el repo, sin secretos, bajo `docs/Demo-BD/`): guía del entorno y de instalación, catálogo de la base y
conteos, escenarios, usuarios y accesos (roles y permisos; **sin contraseñas**), generación y regeneración, reporte de
validación, notas de versión.

## 7. Reglas de consistencia (las valida el script de validación)
Sin ventas sin detalle ni detalles sin encabezado · totales = partidas, descuentos e impuestos · pagos = total · movimientos
de inventario = operaciones que los generan · existencias = historial · recepciones suben inventario · devoluciones y
cancelaciones revierten · movimientos de caja dentro de turnos válidos · cortes y cierres = operaciones del turno · saldos de
cuentas por cobrar y por pagar · estados válidos · sin huérfanos · coherencia empresa, sucursal, caja y usuarios · la bitácora conserva la trazabilidad.

## 8. Escenarios especiales
Producto agotado y bajo mínimo · producto inactivo · descuento (el mayor, nunca sumados) · varios métodos de pago ·
operación sin permiso · caja cerrada · devolución parcial y total · compra recibida parcial · diferencia en corte ·
usuario inactivo · dispositivo no autorizado · duplicado por idempotencia · operación cancelada. Cada uno documenta si es
válido o rechazado y el resultado esperado.

## 9. Versionado y regeneración
El paquete registra versión del frontend y del backend, huella del esquema (migraciones), commit, fecha, versión del
generador y del instalador. Un respaldo de una versión anterior se detecta y se rechaza. Regenerar todo (aplicación,
esquema, catálogos, movimientos, respaldo, instalador) es un solo comando reproducible; no se mantienen guiones sobre
estructuras obsoletas.

## 10. Criterios de aceptación (medibles)
- [ ] Inventario funcional (D0) aprobado; solo se generan datos de lo implementado.
- [ ] Volúmenes de §4 (o los confirmados) alcanzados y verificados por conteo.
- [ ] 100 % de los catálogos funcionales poblados y visibles en la interfaz.
- [ ] Todas las reglas de §7 pasan en el script de validación (0 violaciones).
- [ ] Respaldo restaurado y verificado en una instancia limpia.
- [ ] Instalación desde cero termina con éxito, muestra la URL y las credenciales aleatorias una sola vez.
- [ ] Flujos principales recorridos de extremo a extremo: abrir turno, vender, cobrar, devolver, comprar, recibir, ajustar, kardex, corte, cierre, reportes.
- [ ] El instalador de pruebas rechaza apuntar a una base productiva (prueba negativa).
- [ ] Ningún secreto ni dato real en el repo ni en el paquete (detector de secretos limpio).
- [ ] Reporte de validación con ejecutadas, aprobadas, fallidas, pendientes y limitaciones.

## 11. Ejecución
Ordenado por Ortega el 2026-12-08 (sin esperar el cambio de autorización). El coordinador lanza D0 con Opus, congela contratos y reservas, y paraleliza D1 y D3.
Mientras un agente trabaja, el coordinador anticipa la siguiente ficha (MP-OIR). Las decisiones que requieran a Ortega se
detienen de forma aislada y el resto avanza.
