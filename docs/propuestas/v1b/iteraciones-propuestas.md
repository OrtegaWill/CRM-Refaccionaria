# Iteraciones propuestas — Ola V1-b (BORRADOR)

No se lanza ninguna hasta que SPEC-COM-002 y SPEC-FIN-002 estén **Aprobadas** y el coordinador apruebe el
plan (DEC-032). Rutas relativas a `refaccionarias-platform/`. Reserva **por módulo** en el servidor (carpeta,
migraciones y pruebas; `plan-terminacion.md` §5.2) y por carpeta de `app/` en pantallas. Todas complejas
(DEC-104) salvo S0. Nombres provisionales V1B-nn; el coordinador asigna los IT-nnn.

## Carriles y orden

```
FIN servidor:   F1 ──► F2 ──► F3 ──► F4
COM servidor:   C1 ──► C2 ──► C3 ──────► C4 (necesita F1 integrada)
Pantallas COM:        PC1 (tras C1, C2) ──► PC2 (tras C3) ──► PC3 (tras C4)
Pantallas FIN:                 PF1 (tras F2) ──► PF2 (tras F3)
Núcleo:         S0 (en cualquier momento, tras DN-25)
Cierre:         X1 (todo integrado)
```

Paralelismo máximo: un carril FIN, uno COM y uno de pantallas a la vez (tres programadores, DEC-222). Dentro
de cada carril, en serie: comparten carpeta del módulo, migraciones y archivo de rutas.

## Iteraciones

| Id | Qué | Historias | Archivos reservados (crea o modifica) | Depende |
|---|---|---|---|---|
| **F1** | Contrato `IPorPagar` congelado; `fin/0007` (documento por pagar, candado de proveedor, saldo a favor de proveedor); implementación del contrato; `GET /fin/por-pagar`, `/{id}`, programación; declaración de permisos `fin.cxp.*` | US-FIN-011a | `src/backend/Modulos/Finanzas/**`; `database/migrations/fin/0007_*`; `src/backend/Pruebas/Integracion/Finanzas/PorPagar*` (nuevos) | aprobación |
| **F2** | `fin/0008` pagos, aplicación, serie, formas de pago; pago y reversa autorizada; eventos | US-FIN-011b | `src/backend/Modulos/Finanzas/**`; `database/migrations/fin/0008_*`; `…/Integracion/Finanzas/PagosProveedor*` | F1 |
| **F3** | Saldo a favor de proveedor (aplicar y revertir); estado de cuenta; verificación diaria de por pagar; proceso abierto al deshabilitar | US-FIN-011c | `src/backend/Modulos/Finanzas/**`; `…/Integracion/Finanzas/SaldoFavorProveedor*`, `EstadoCuentaProveedor*` | F2 |
| **F4** | `fin/0009` saldos iniciales de proveedores (simular, aplicar, revertir), patrón de FIN-001 §14 | US-FIN-013 | `src/backend/Modulos/Finanzas/**`; `database/migrations/fin/0009_*`; `…/Integracion/Finanzas/SaldosInicialesProveedor*` | F3; DN-17 |
| **C1** | `com/0003` requisición; rutas, estados derivados, motivos; declaración de `com.requisicion.registrar` | US-COM-010 | `src/backend/Modulos/Compras/**`; `database/migrations/com/0003_*`; `…/Integracion/Compras/Requisiciones*` | aprobación |
| **C2** | `com/0004` cotizaciones y comparación | US-COM-011 | `src/backend/Modulos/Compras/**`; `database/migrations/com/0004_*`; `…/Integracion/Compras/Cotizaciones*` | C1 |
| **C3** | `com/0005` orden, `com_compra.orden_id`; confirmar con límite y 428; enviar crea compra; cancelar y cerrar; declarar `com.compra.autorizar`; ajustar sugerencia si hiciera falta | US-COM-012, 016 | `src/backend/Modulos/Compras/**`; `database/migrations/com/0005_*`; `…/Integracion/Compras/Ordenes*`; **más** las pruebas de COM de E1 que fallen por `documento_proveedor` nulo (`…/Integracion/Compras/*` existentes) | C2 |
| **C4** | `com/0006` documento del proveedor; llamada opcional a `IPorPagar`; tolerancia y 428; cancelar; `GET /com/recepciones?sinDocumento` | US-COM-017 | `src/backend/Modulos/Compras/**` (incluye el `.csproj` de `Compras.Aplicacion`: referencia a `Finanzas.Contratos`); `database/migrations/com/0006_*`; `…/Integracion/Compras/DocumentosProveedor*`; `src/backend/Pruebas/Arquitectura/FronterasDeModulosPruebas.cs` y `ModulosDeNegocioPruebas.cs` | C3; **F1 integrada** |
| **S0** (simple) | Semilla de roles para los permisos nuevos según DN-25 | — | `database/migrations/core/00nn_permisos_v1b.sql` (nuevo) | DN-25; C1 y F1 declaran los permisos |
| **PC1** | Pantallas de requisición y de cotizaciones con comparación | US-COM-010, 011 | `src/frontend/aplicacion/src/app/compras/requisicion*`, `cotizacion*` (nuevos); `app/compras/rutas.ts`, `permisos.ts`, `lecturas.ts`; `app/cascaron/menu.ts` | C1, C2 |
| **PC2** | Orden: alta desde requisición o cotización, confirmar con diálogo de autorización, enviar, imprimir, cancelar, cerrar | US-COM-012, 016 | `app/compras/orden*` (nuevos); `app/compras/rutas.ts`, `permisos.ts`, `lecturas.ts`, `compra-detalle.ts` (muestra la orden de origen) | C3; PC1 |
| **PC3** | Documento del proveedor (factura y nota de crédito) con selección de recepciones o devoluciones y aviso de diferencia | US-COM-017 | `app/compras/documento-proveedor*` (nuevos); `app/compras/rutas.ts`, `permisos.ts` | C4; PC2 |
| **PF1** | Por pagar, vencimientos y programación; pago y reversa | US-FIN-011a, b | `app/credito/por-pagar*`, `pago-proveedor*` (nuevos); `app/credito/rutas.ts`, `permisos.ts`, `comun-fin.ts`; `app/cascaron/menu.ts` | F2 |
| **PF2** | Saldo a favor de proveedor y estado de cuenta imprimible | US-FIN-011c | `app/credito/saldo-favor-proveedor*`, `estado-cuenta-proveedor*` (nuevos); `app/credito/rutas.ts` | F3; PF1 |
| **X1** | Criterios literales AC-V1B-01 a 18, volumen, mutaciones listadas en §10 de cada borrador; demo «requisición → orden → recepción → por pagar → pago» | todas | `src/backend/Pruebas/Integracion/Compras/CriteriosLiteralesV1b*`, `…/Finanzas/CriteriosLiteralesV1b*`; `volumen.yml` | todo |

Total: 15 (14 complejas + S0 simple), una más que el tope del plan (10 a 14) por la carga inicial F4.
Si DN-17 queda fuera de la ola, F4 sale y son 14.

## Choques revisados

- **`app/cascaron/menu.ts`**: lo tocan PC1 y PF1. No pueden estar abiertas a la vez; PF1 espera a que PC1 se
  integre o el coordinador le pasa la reserva.
- **`app/compras/rutas.ts` y `permisos.ts`**: PC1, PC2, PC3 en serie (mismo carril).
- **`Finanzas.Contratos`**: solo los toca el carril FIN; C4 solo lo **referencia** desde el `.csproj` de COM.
  F1 debe estar integrada antes de abrir C4 (L5: contrato antes de programar).
- **Pruebas de arquitectura**: solo C4.
- **Migraciones de `core`**: solo S0; numerar tras las de la Ola 1 abiertas en ese momento.
- **Con otras olas**: COM y FIN de E1 tienen correcciones de la Ola 1 (H-45 en FIN). Ninguna iteración V1-b se
  abre mientras haya una iteración de la Ola 1 con reserva en `Modulos/Finanzas` o `Modulos/Compras`.

## Riesgos

- C3 cambia una columna de `com_compra` de E1 (nulo en `documento_proveedor`): riesgo de regresión en compras
  de E1; corre toda la batería de COM en la CI. Segunda revisión con Opus (dinero e inventario, DEC-170) en
  C3, C4, F2 y F3.
- Dudas de diseño sin respuesta (DN-02, 09, 10, 11, 14, 18) bloquean C3, C4 y F2. C1, C2 y F1 pueden empezar
  con DN-01, 04, 05 y 09 contestadas.
