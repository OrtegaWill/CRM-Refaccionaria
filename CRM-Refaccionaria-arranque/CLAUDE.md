# Sistema Integral para Refaccionarias — CLAUDE.md

> Versión actualizada el 25 nov 2026 para la estrategia de 4 agentes
> (coordinador / programador / revisor / aprobador). Es el mismo
> CLAUDE.md del arranque anterior, con solo la sección de roles
> actualizada: el original decía planner / developer / reviewer /
> explorer, que ya no es el reparto decidido. Copiar este archivo a la
> raíz del repo, no el del paquete anterior.
> Fuente: FRD Nexus Autoparts v1.0 (23 nov 2026).

## Qué es
Sistema local-first multi-sucursal para refaccionarias en México.
Referencia funcional: Nexus Autoparts (FRD v1.0, 24 págs., 23 nov 2026).
Arquitectura: Angular + ASP.NET Core + MySQL por sucursal, portal
Laravel, sincronización central futura. On-premise: sin nube como
solución principal. Trabajo con datos reales de mostrador: no inventar
precios, existencias ni compatibilidades.

## Stack y comandos
- Frontend: Angular (POS de mostrador, PWA; debe funcionar sin internet).
- Backend: ASP.NET Core, API por sucursal.
- Base de datos: MySQL por sucursal.
- Antes de tocar código: leer el FRD (`docs/nexus-autoparts-analisis-frd.pdf`)
  y el backlog (`docs/backlog-mvp-claude-code.md`).
- Comandos de build/test/lint: [completar al crear el repo].
- Nunca commitear secretos, credenciales ni datos fiscales reales.

## Reglas duras (del FRD, RN-01–RN-28)
1. Compatibilidad SOLO por tabla de aplicaciones
   marca-modelo-año-motor (RN-01). Nunca afirmar compatibilidad por
   similitud de nombre. Sin aplicación confirmada: "verificar" y
   derivar a cotización, nunca precio cerrado.
2. El paso Motor es obligatorio antes de listar partes dependientes
   de versión (RN-02). No rellenar con partes de otro motor.
3. Números de parte siempre normalizados: mayúsculas, sin guiones,
   espacios ni ceros decorativos (RN-03).
4. Parte OEM ≠ Parte Comercial. La OEM identifica y cruza; la
   comercial se vende. Referencia cruzada bidireccional en búsqueda,
   sustitución direccional (RN-04).
5. Inventario append-only (RN-13): ningún movimiento se edita ni se
   borra; se compensa con movimiento contrario referenciado. La
   existencia es saldo calculado por parte-sucursal-bodega, nunca un
   campo editable (RN-14).
6. Venta en negativo prohibida por defecto (RN-16). Faltante: parcial,
   traspaso o anticipo — decidir antes de cobrar (RN-11).
7. Descuento o precio fuera de política exige autorización con
   registro de autorizador (RN-12). Acciones sensibles (cancelar,
   ajustar, autorizar) exigen rol y quedan en bitácora (RN-28).
8. Precios: cambios aplican a ventas nuevas; cotizaciones vigentes y
   ventas históricas no cambian (RN-25). Cada venta guarda el precio
   aplicado y la descripción/número con los que se vendió.
9. CFDI 4.0: un folio se factura una sola vez (RN-18); sin datos
   fiscales válidos no hay factura individual, la venta va a factura
   global (RN-17). Devolución facturada genera nota de crédito
   relacionada, nunca edición del CFDI.
10. Venta offline usa folio provisional reconciliable; prohibido
    duplicar folio o timbrado al sincronizar (RN-23).
11. Una sola fuente de existencia para mostrador, web, WhatsApp. Sin existencia en red, la ficha pública no
    promete precio ni entrega: deriva a cotización (RN-05, RN-06).

## Qué NO construir en el MVP
Tienda en línea con carrito y pago público, IA por foto/voz,
contabilidad completa, app nativa, Mini Rack. MVP = 1 sucursal:
catálogo + POS + inventario + CFDI, con criterio de salida de 2
semanas vendiendo, facturando y cuadrando inventario solo con el
sistema.

## Flujo de trabajo con Claude Code
- Plan mode antes de tocar código en cada épica; plan técnico
  aprobado antes de programar.
- Un cambio = una épica o una historia del backlog, con su criterio
  de aceptación verificado (no solo "compila").
- Agentes por rol (ver `.claude/agents/`): el coordinador es la
  sesión principal y lanza a los otros tres como subagentes con la
  herramienta Task. Context7 para la documentación de ASP.NET Core /
  MySQL / Angular.
- Probar con volumen realista desde la Fase 0: el catálogo de
  aplicaciones y cruzadas es la tabla cara, no el inventario.
- Roles por modelo: coordinador (Opus, sesión principal, planifica
  y nunca escribe código); programador (Sonnet) ejecuta una iteración
  por sesión; revisor (Sonnet) verifica contra el criterio de
  aceptación en sesión distinta a la del programador; aprobador
  (Opus) verifica la aceptación de negocio solo en puertas de
  aceptación y prepara el paquete para la firma humana.
  El explorer del paquete anterior queda fuera del sprint: sus
  lecturas rápidas las hace el coordinador con sesiones cortas.
- La aceptación final es humana (Ortega / Eliseo). Ningún agente
  firma por el cliente ni activa un pago.
