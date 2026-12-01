# SPEC-SYN-001 — Terminales autorizadas y bandeja de salida

| | |
|---|---|
| Módulo | SYN |
| Entrega | E1 |
| Estado | **Aprobada** el 2026-11-30 por el dueño del producto (DEC-060) |
| Depende de | SPEC-CORE-001 |
| Decisiones | ADR-009, ADR-010; DEC-038 |

## 1. Objetivo

Que solo los equipos autorizados operen y que cada operación deje listo su evento para una consolidación futura.

## 2. Alcance

Incluye: Registro de terminales y tipos; enrolamiento local por código; validación por petición; bloqueo y reactivación; registro del dispositivo en cada operación; indicador de conexión; escritura de la bandeja de salida.

No incluye: Envío, recepción, cola de revisión, distribución, monitoreo y consola central (V1); operación sin servidor de sucursal (V2).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-SYN-001 a 006 |
| Reglas | BR-SYN-001 a 004 |
| Historias | US-SYN-001 a 004 |
| Casos de uso | UC-SYN-01 |
| Criterios de aceptación | AC-SYN-01, 02, 03; CP-SYN-50 a 52 |

## 4. Entidades y modelo de datos

`syn_dispositivo`, `syn_codigo_enrolamiento`, `syn_bandeja_salida`. Diccionario de datos §13. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Terminales | `GET`, `POST /syn/dispositivos`; `POST /{id}/codigo`, `/bloquear`, `/reactivar` | `syn.dispositivo.administrar` |
| Enrolamiento | `POST /syn/enrolamiento` (código y huella del equipo) | Sin sesión |
| Estado | `GET /syn/estado` (conexión de la sucursal con internet y con el central) | Sesión |

## 6. Flujos

1. Enrolamiento: diagrama de `04-architecture/arquitectura-seguridad.md` §1.
2. Validación: el canal de peticiones busca el token de dispositivo por su resumen; exige estado activo y sucursal coincidente; registra la última actividad con baja frecuencia.
3. Tipo de terminal: una tabla de configuración indica qué módulos admite cada tipo.
4. Bandeja de salida: el servicio de eventos del núcleo inserta el evento en la misma transacción, con secuencia consecutiva por sucursal.

## 7. Validaciones

- Código de 8 dígitos, un solo uso, 15 minutos.
- Límite de intentos de enrolamiento por origen.
- Nombre de terminal único por sucursal.
- No se puede bloquear la terminal desde la que se está operando sin confirmación.

## 8. Excepciones y recuperación

- Token de terminal borrado del navegador: nuevo enrolamiento.
- Terminal bloqueada con sesión abierta: la siguiente petición se rechaza.
- Bandeja de salida sin central configurado: purga por antigüedad según parámetro.

## 9. Seguridad

El token de terminal se guarda en el servidor solo como resumen. El enrolamiento queda en bitácora. La ruta de enrolamiento es la única, junto con el inicio de sesión y la consulta de salud, que no exige sesión.

## 10. Pruebas

Integración: petición sin dispositivo; dispositivo de otra sucursal; código vencido y reutilizado; enrolamiento sin internet; tipo de terminal no admitido; evento presente si y solo si la operación se confirmó; secuencia sin huecos en concurrencia. Seguridad: PS-03, PS-04.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Dispositivo`, `CodigoEnrolamiento`, `EventoSalida` |
| Contratos | `Sincronizacion.Contratos.IDispositivos`; implementa el almacén de eventos que usa `Core.Contratos.IEventos` |
| Casos de uso | `RegistrarDispositivo`, `GenerarCodigo`, `EnrolarDispositivo`, `BloquearDispositivo`, `ReactivarDispositivo`, `ConsultarEstadoConexion`, `PurgarEventos` |
| Infraestructura | Paso de dispositivo en el canal de peticiones |
| Rutas (DEC-067) | grupo `Dispositivos`, grupo `Enrolamiento`, grupo `Estado` |
| Migraciones | Tres tablas; tipos de terminal y módulos admitidos |
| Interfaz | Administración de terminales; pantalla de enrolamiento; indicadores de conexión en la barra superior |
| Orden | 1) dispositivos; 2) enrolamiento; 3) validación en el canal; 4) tipos de terminal; 5) bandeja de salida; 6) indicadores |

## 12. Preguntas abiertas

Ninguna cambia el diseño: son valores de parámetros o evaluaciones para una etapa posterior. No impidieron la aprobación (DEC-060). Los valores deben estar definidos antes de liberar; mientras tanto se construye con valores de prueba (`10-sdd/metodologia-sdd.md` §5, regla 4).

1. ~~Tipos de terminal del cliente y qué módulos abre cada uno~~ **Resuelta (DEC-095):** Caja, Mostrador, Almacén, Administración y Taller (E2).
2. ~~Retención de eventos mientras no exista el central~~ **Resuelta por omisión (DEC-096, revisable):** 90 días.

**Cambio pendiente de incorporar (SC-010, ADR-016):** la credencial de la terminal pasa a ser un par de claves con prueba de posesión; se reescriben §2, §5, §6, §7, §9 y §11 al planear SYN-001a.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-11-30 | Aprobada (DEC-060) |
