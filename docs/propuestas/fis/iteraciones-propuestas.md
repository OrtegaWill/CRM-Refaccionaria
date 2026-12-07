# Iteraciones propuestas — FIS, adaptador de CFDI Express (iteración H de SPEC-FIS-001) (BORRADOR)

Plan técnico propuesto por un agente de documentos el 2026-12-06. **No lanza nada.** Nada se programa
mientras SPEC-FIS-002 siga en Borrador (DEC-032); su aprobación la decide Ortega, porque DEC-243 punto 12
deja lo fiscal real y SPEC-FIS-002 fuera de la delegación. Nombres provisionales FX-n; el coordinador asigna
los IT-nnn y confirma las reservas contra `docs/estado.md`. Rutas relativas a `refaccionarias-platform/`.

## Entrada

- SPEC-FIS-002 actualizada con las respuestas escritas del proveedor (contrato, errores, idempotencia de
  72 h con consulta antes de reenviar, reconciliación, cancelación, límites; casos CP-FIS-116 a 131).
  Contraste completo: `docs/borradores/cfdi-express-respuestas.md` §6.
- SPEC-FIS-001 A a G construidas contra `ProveedorSimulado` (puerto). `fis` apagada. Migración libre: `fis/0007`.
- **Dos simuladores distintos.** `ProveedorSimulado` (ya existe, `Fiscal.Simulador`) imita el **puerto**.
  Lo nuevo es un **servidor HTTP falso** que imita **el contrato real del proveedor**: rutas, códigos y
  encabezados confirmados por escrito. Igual que con el central (DEC-138: solo existe simulado hasta su
  ola), aquí el falso permite construir y probar sin cuenta ni red. Vive solo en pruebas; nunca en `Release`.

### Lo que el falso reproduce (solo lo confirmado)

| Comportamiento | Fuente |
|---|---|
| `POST /v1/invoices` → 201 `stamped` o 202 `stamping`; `GET /v1/invoices/{id}` hasta `stamped` | R1 |
| `Idempotency-Key` obligatoria (1 a 255); misma clave y cuerpo ya resuelta → respuesta original con `Idempotency-Replayed: true`, sin otro timbre; en proceso → 409 `request_in_flight`; otro cuerpo → 422 `idempotency_key_reuse` | R1 |
| Vigencia de la clave configurable (por omisión 72 h, reloj inyectado) | R1 |
| 400 `validation_error` (con `fecha_out_of_range`), 422 `sat_rejected` con código SAT en el detalle, `stamp_failed` con `failure.code` y `failure.detail` | R2 |
| 429 `rate_limited` con `Retry-After` (300 por minuto por llave, configurable); 503 `pac_unavailable`; 500 `internal_error` que **a veces sí timbró** | R2, R9 |
| `needsReconciliation: true` con saldo reservado, que se resuelve cuando la prueba lo ordena | R2 |
| Dos PAC: un reintento con la misma clave puede completarse con «el otro» (certificador distinto en el timbre ficticio) | R3 |
| `GET /v1/invoices` con `serie`, `q`, `status`; `limit` máximo 100, por omisión 10; paginación | R4 |
| Sin descuento por concepto; `cartDiscount`; `lineDecimals` 2 o 6; `quantity` y `unitPrice` mayores que cero; hasta 1,000 conceptos | R5, R9 |
| `POST /v1/invoices/{id}/cancel` con clave; 202 `cancelled` con `cancellation.acuseUrl`; 202 `cancel_pending`; 422 `sat_rejected` con `satStatus` y `satMessage`; cuenta timbres por cancelación | R6 |
| `Authorization: Bearer`; prefijos `sk_test_` y `sk_live_`; `livemode` en cada recurso; 401, 402, 403 | R7 |
| `POST /v1/invoices/preview` (valida sin timbrar) | R8 |
| Ligas de descarga que vencen (15 min, reloj inyectado) | R10 |

**Lo que el falso no inventa:** la regla de redondeo del proveedor por concepto, el criterio de prorrateo de
`cartDiscount`, la aceptación del receptor en la cancelación, el código de cuenta suspendida y la duración de
`needsReconciliation`. Donde hacen falta, el falso los toma **de la prueba** (cada caso dice qué devuelve) y
el caso queda marcado «pendiente de dato» hasta la certificación.

## Carriles y orden

```
S1 contrato:   FX1 (falso HTTP + pruebas de contrato)  ─┐
S2 núcleo FIS: FX2 (puerto, fis/0007, cola §6.2.1, D-07) ─┴─► FX3 (adaptador) ─► FX5 (cancelación) ─► FX7 (cierre)
S3 armado:                     FX2 ─► FX4 (precio neto + medición del paso 2)    (espera CE-13 para cerrar)
P  pantalla:                                       FX3 ─► FX6 (proveedor de timbrado)
Fuera:  FX8 global con el proveedor (espera CE-15) · CERT certificación en sandbox (espera cuenta, CO-29)
```

FX1 y FX2 pueden ir en paralelo (archivos disjuntos). FX3 necesita los dos. FX4 y FX3 no comparten
archivos y pueden ir en paralelo después de FX2. Todas son **complejas** (DEC-104: CFDI, dinero,
concurrencia): integración .NET obligatoria (≤10 min por corrida), revisor y, en FX2 a FX5, **segunda
revisión con Opus** (DEC-170: facturación y dinero).

## Iteraciones

| Id | Contenido | Casos | Depende | Archivos reservados (crea · modifica) |
|---|---|---|---|---|
| **FX1** | Servidor HTTP falso del proveedor (en proceso, `HttpMessageHandler`, reloj inyectado) y **pruebas de contrato con literales propios** (L4, L5) de cada fila de la tabla de arriba. No toca producción | — (base de 116 a 131) | SPEC-FIS-002 aprobada | Crea `src/backend/Pruebas/Integracion/Fiscal/CfdiExpress/Falso/**` y `src/backend/Pruebas/Integracion/Fiscal/CfdiExpress/ContratoDelFalsoPruebas.cs` (hoy no hay proyecto de pruebas compartido; si las unitarias también lo necesitan, el coordinador decide dónde vive). Modifica: ninguno (si el proyecto de pruebas necesita referencia nueva, el `.csproj` de pruebas queda en su reserva) |
| **FX2** | Puerto: `RechazoDefinitivo`, `DescuentoPorConcepto` e id opaco del proveedor (T-H5). Migración `fis/0007` (`'solicitud'`, `proveedor_documento_id`, `clave_primer_envio_en`). Cola: consulta antes de reenviar (§6.2.1) como regla pura con reloj inyectado, 429 como `NoDisponible`, D-07 (§6.8). `ProveedorSimulado` con las capacidades nuevas configurables | 102 a 107, 117 a 124 (con el simulador de puerto) | SPEC-FIS-002 aprobada; enmienda de SPEC-FIS-001 (T-H4) | Crea `database/migrations/fis/0007_solicitud_al_proveedor.sql`, `Fiscal.Aplicacion/Cola/ConsultaAntesDeReenviar.cs` y sus pruebas. Modifica `Fiscal.Aplicacion/Proveedores/PuertoDelProveedor.cs`, `Cola/ProcesadorDeCola*.cs`, `Cola/ReglasDeRecuperacion.cs`, `Cola/ReglasDeLaCola.cs`, `Fiscal.Simulador/ProveedorSimulado.cs`, pruebas existentes de cola y recuperación en `Pruebas/{Unitarias,Integracion}/Fiscal/`. **Compartido:** la migración (regla de exclusividad 6) |
| **FX3** | Proyecto nuevo `Modulos/Fiscal/Fiscal.CfdiExpress`: cliente HTTP (Bearer, `Idempotency-Key`, `Retry-After`, `livemode`, sin registrar cuerpos), `ClasificadorDeRespuestas`, `BuscadorPorSerieYFolio` (todas las páginas), vista previa (§6.1.2), descarga con liga vencida, `VerificadorDeTimbradoAjeno` (§6.4, sin fijar el PAC), `ProbarAsync`. Rutas de credenciales §5.2 y lector de credenciales (T-H1). Registro en `FiscalModulo` | 100, 101, 108 a 112, 114 a 125, 127, 130, 131 (contra FX1) | FX1, FX2 | Crea `Modulos/Fiscal/Fiscal.CfdiExpress/**`, `Pruebas/{Unitarias,Integracion}/Fiscal/CfdiExpress/**`. Modifica `Fiscal.Api/FiscalModulo.cs`, `Fiscal.Api/RutasDeFiscal.cs`, `Fiscal.Api/Plataforma.Fiscal.Api.csproj`, `Fiscal.Aplicacion/Emisor.cs`, `Fiscal.Aplicacion/Secretos.cs`, `Fiscal.Aplicacion/ErroresFiscales.cs`. **Compartidos:** `Plataforma.sln` y, si hiciera falta, `Directory.Packages.props` (no se prevé paquete) |
| **FX4** | Armado con `DescuentoPorConcepto = false` (precio neto, `descuento = 0`, `importe = base`), ajuste **solo con el paso 2**, `ConvertidorDeSolicitud` puro (`pricesIncludeTax: false`, `lineDecimals` 6, nunca `cartDiscount`), guardado de la solicitud `tipo = 'solicitud'` en `SolicitarComprobante`. **Medición sin red** del paso 2 con el volumen de SPEC-FIS-001 §6.1 punto 10: cuántas ventas quedan sin solución (resultado al coordinador, no se decide aquí) | 126, 128 | FX2. Para cerrar: CE-13 (regla de redondeo del proveedor) | Crea `Fiscal.CfdiExpress/ConvertidorDeSolicitud.cs` **solo si FX3 ya cerró** (si no, el convertidor va en `Fiscal.Aplicacion/Proveedores/` y FX3 lo mueve; lo decide el coordinador), pruebas del armado neto. Modifica `Fiscal.Dominio/Armado/**` (cuadre), `Fiscal.Aplicacion/Comprobantes/SolicitarComprobante.cs` y `RevisarComprobante.cs` |
| **FX5** | Cancelación por el adaptador: `CancelarAsync` (clave `{referencia}-c{n}`, nueva solo tras respuesta definitiva), `ConsultarEstadoAsync`, acuse guardado en los 15 minutos de la liga, `cancel_pending` a atención por tiempo | 113, 129 | FX3 | Modifica `Fiscal.CfdiExpress/**` (ya de esta línea), `Fiscal.Aplicacion/Cola/ProcesadorDeCola.Cancelacion.cs`, `Comprobantes/CancelarComprobante.cs`, sus pruebas |
| **FX6** | Pantalla «Proveedor de timbrado» en configuración fiscal: ambiente, llave (sin mostrarla nunca), «Probar», estado. Programador de pantallas | Pruebas de pantalla | FX3 | `src/frontend/aplicacion/src/app/fiscal/` (archivos de la sección nueva) y `bibliotecas/nucleo/fiscal/` (servicio); el coordinador fija la lista exacta |
| **FX7** | Cierre: mutaciones de SPEC-FIS-002 §10 (1 a 14) y de SPEC-FIS-001 que toque el cambio, prueba de paquete `Release` sin el falso ni el simulador, resumen de una página | 115; mutaciones | FX2 a FX5 | Solo pruebas y la ficha |
| FX8 | Global con el proveedor: ventas con varias tasas | — | **CE-15** | No se propone todavía |
| CERT | Certificación en sandbox (lista de liberación §7.2 de SPEC-FIS-001; CO-29) | Casos del contador; CP-FIS-126 contra `preview` | FX3 a FX5; cuenta de sandbox | Nada del repositorio |

## Qué requiere la cuenta de sandbox (solo Ortega)

Ningún agente crea cuentas ni llaves, ni recibe `sk_live_`. Para CERT, Ortega:
1. Crea la cuenta en el tablero del proveedor y una llave `sk_test_` (gratis e ilimitado, R8).
2. Registra un emisor **de prueba** con el RFC y el CSD de prueba que publica el SAT (R8). No es el CSD del
   negocio; el del negocio sigue bajo D-15 y CO-35.
3. Captura la llave en la PC de certificación por `PUT /emisor/proveedor` (ambiente `pruebas`), nunca en el
   repositorio, la CI, una ficha ni un mensaje.
4. Corre o acompaña los casos de CO-29 y CP-FIS-126 contra `preview`; el resultado va al acta, sin XML.

El CSD de prueba del SAT es público y no es del negocio: cargarlo en el sandbox no necesita CO-35, que
sigue rigiendo para el certificado real (D-15). Recomendación en `dudas.md` (DF-07).

Lo que el sandbox **no** prueba (sin saldo, 409, 500, 503, `needsReconciliation`, dos PAC) se cubre con FX1.

## Riesgos

| Riesgo | Control |
|---|---|
| Doble timbre por rearmar tras un envío incierto o una búsqueda vacía | §6.2.1; mutaciones 9 a 11; segunda revisión Opus en FX2 y FX3 |
| El total timbrado difiere del ticket por el redondeo del proveedor | Vista previa antes del primer envío; verificación §6.4; FX4 no cierra sin CE-13; tope `fis.ajuste_centavos_maximo` [CONT] sin tolerancia nueva |
| El paso 2 solo no cuadra una parte de las ventas | Medición en FX4 antes de aprobar el cierre; si el porcentaje es alto, decide Ortega con el contador |
| Una llave `sk_live_` capturada como pruebas | Prefijo y `livemode` (CP-FIS-130) |
| Presupuesto de 300 por minuto compartido entre sucursales | `Retry-After`; aviso de cola; ajuste por cuenta lo pide Ortega |
| Pruebas de tiempo frágiles (72 h, 15 min, `Retry-After`) | Reloj inyectado; nada de esperas reales |
| Choque de archivos con otra iteración de Fiscal | Reservas FX2, FX3 y FX4 disjuntas; la migración y `Plataforma.sln` con un solo programador |
| El falso se cuela al instalador | Vive solo en pruebas; CP-FIS-115 y FX7 |
| Se confunde el falso con el contrato real | Cada respuesta del falso cita su R-n; lo no confirmado lo pone la prueba y queda «pendiente de dato» |

## Lo que no se hace

Encender `fis`; cargar el CSD del negocio; usar `sk_live_`; escribir precios, RFC, contactos o datos reales;
la global con el proveedor (CE-15); la cancelación real con un cliente (CE-10); el correo (I); el
complemento de pago (J).
