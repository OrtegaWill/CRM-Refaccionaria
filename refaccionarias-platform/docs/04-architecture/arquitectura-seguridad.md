# Arquitectura de seguridad y operación

Fase 3 — 2026-11-29 — Estado: línea base (DEC-056); ADR-010 y ADR-011 aceptados (DEC-059)

## 1. Identidad: quién y desde dónde

Dos identidades en cada petición (BR-SYN-001):

| Identidad | Credencial | Vida | Se revoca |
|---|---|---|---|
| Dispositivo | Token de terminal emitido en el enrolamiento; se guarda en la terminal y se envía en un encabezado propio | Larga; hasta bloqueo o baja | Al bloquear la terminal: efecto inmediato en la sucursal |
| Usuario | Token de acceso de corta duración firmado por el servidor de la sucursal, más un token de renovación ligado al dispositivo | Acceso: minutos. Renovación: la jornada | Al cerrar sesión, bloquear al usuario o cerrar sesiones de forma remota |

El token de acceso contiene usuario, organización, empresa, sucursal y dispositivo. Los permisos no viajan en el token: se consultan en el servidor en cada petición, para que un cambio de rol tenga efecto de inmediato.

### Enrolamiento local

```mermaid
sequenceDiagram
    participant A as Administrador
    participant S as Servidor de sucursal
    participant T as Terminal nueva
    A->>S: Registrar terminal (nombre, tipo) y pedir código
    S-->>A: Código de 8 dígitos, válido 15 minutos, un solo uso
    A->>T: Captura el código en la terminal
    T->>S: Código + huella del equipo
    S->>S: Valida vigencia y uso
    S-->>T: Token de terminal
    S->>S: Bitácora
```

No interviene el nivel central (resuelve C-17). En V1 el central puede ver y bloquear terminales; el bloqueo llega a la sucursal en la siguiente sincronización, y el administrador local siempre puede bloquear de inmediato.

## 2. Autorización

Modelo en `02-requirements/permisos.md`. Reglas de implementación:

1. Toda verificación ocurre en el servidor. La aplicación web oculta lo que el usuario no puede hacer solo por comodidad.
2. Cada operación de la API declara el permiso que exige; una operación sin permiso declarado no arranca (prueba automática).
3. El alcance se resuelve con la sucursal de la sesión.
4. Los límites (porcentaje, monto) se evalúan en el caso de uso; superarlos abre el flujo de autorización del núcleo.
5. Acceso a un recurso de otra empresa o sucursal: respuesta "no encontrado", no "prohibido", para no revelar existencia.
6. Restricción por dato además de por operación: el mecánico solo ve órdenes donde está asignado; el vendedor, sus tareas; el cajero, su turno.

## 3. Protección de la información

| Dato | En tránsito | En reposo | Acceso |
|---|---|---|---|
| Contraseñas | TLS | Derivación resistente con sal | Nadie |
| Tokens de terminal y de renovación | TLS | Solo su resumen criptográfico | Nadie |
| Certificados y llave del emisor fiscal, credenciales del PAC | TLS | Cifrados con una llave que vive fuera de la base | Solo el módulo fiscal |
| Datos personales y fiscales de terceros | TLS | Base de datos con acceso restringido; respaldos cifrados | Por permiso |
| Fotografías y firmas | TLS | Sistema de archivos con acceso solo del servicio; respaldos cifrados | Por permiso sobre la entidad |
| Costos y márgenes | TLS | — | Permiso específico (`cat.costo.consultar`) |

Secretos: fuera del código y del repositorio; en el servidor de la sucursal, en el almacén de secretos del sistema operativo o en un archivo protegido con permisos mínimos; en el central, en un servicio de secretos. El análisis automático de secretos corre en cada integración (NFR-SEG-05).

## 4. Auditoría

| Qué | Cómo |
|---|---|
| Altas y cambios de entidades | Registro automático en la capa de datos: entidad, identificador, valores anterior y nuevo |
| Acciones sensibles | Registro explícito desde el caso de uso, con el identificador de la autorización cuando existe |
| Accesos | Inicio y cierre de sesión, intentos fallidos, bloqueos, enrolamientos |
| Inmutabilidad | La tabla de bitácora no tiene operaciones de actualización ni borrado; el usuario de base de datos de la aplicación no tiene esos privilegios sobre ella |
| Consulta | Por permiso; exportable |
| Conservación | 5 años, a validar (NFR-AUD-02) |

Diferencia entre bitácora y registro técnico: la bitácora es dato de negocio y se respalda con la base; el registro técnico es para diagnóstico, rota y no contiene datos sensibles (NFR-OBS-04).

## 5. Integridad de las operaciones

| Amenaza | Control | Requisito |
|---|---|---|
| Petición repetida por reintento o doble clic | Clave de idempotencia por operación de escritura; el resultado se guarda con la clave | NFR-INT-02 |
| Dos usuarios modifican el mismo registro | Número de versión por registro; el segundo recibe conflicto | ADR-011 |
| Dos ventas por la última pieza | Bloqueo de la fila de saldo dentro de la transacción | NFR-INT-05 |
| Operación a medias | Una transacción por caso de uso | NFR-INT-01 |
| Movimiento duplicado para la misma línea | Llave única por documento, línea y tipo de efecto | BR-INV-009 |
| Folio duplicado | Bloqueo de la serie dentro de la transacción | BR-CORE-006 |
| Factura duplicada | Llave única por documento de venta y tipo de comprobante | BR-FIS-002 |

## 6. Respaldo y recuperación

| Elemento | Diseño |
|---|---|
| Qué se respalda | Base de datos, archivos, configuración y secretos cifrados |
| Frecuencia | Completo diario; incremental cada hora en horario de operación (metas provisionales, DP-23) |
| Destinos | Disco o equipo local distinto del servidor, y copia externa cifrada |
| Verificación | Cada respaldo se valida al terminar; restauración completa de prueba antes de cada liberación y cada trimestre |
| Visibilidad | Estado del último respaldo en la pantalla del administrador; alerta si falla o tiene más de 24 horas |
| Restauración | Procedimiento documentado; al terminar: verificación de saldos, de folios y de la cola de timbrado |

## 7. Monitoreo

| Señal | Fuente | Quién la ve |
|---|---|---|
| Salud del servidor y de la base | Punto de consulta de salud | Administrador; central en V1 |
| Espacio en disco, respaldo, certificado | Tareas de verificación | Administrador (aviso) |
| Saldos inconsistentes | Verificación diaria | Administrador (aviso) |
| Cola de timbrado y bandeja de salida detenidas | Tareas | Administrativo y administrador |
| Errores de aplicación | Registro técnico con correlación | Soporte |
| Intentos de acceso fallidos y terminales rechazadas | Bitácora de accesos | Administrador |

## 8. Amenazas consideradas

| Amenaza | Tratamiento |
|---|---|
| Robo o pérdida de una terminal | Bloqueo de la terminal; sin sesión activa no hay acceso; la terminal no guarda datos de negocio |
| Robo del servidor de la sucursal | Cifrado del disco recomendado en la instalación; respaldo externo; rotación de secretos fiscales |
| Empleado que abusa de descuentos o cancelaciones | Límites por rol, autorización por otra persona, bitácora y reportes de excepciones |
| Empleado que altera existencias | Movimientos inmutables; ajustes solo con autorización; conteo y autorización por personas distintas |
| Acceso a datos de otra empresa | Filtro obligatorio por contexto y pruebas de aislamiento |
| Intercepción en la red local | TLS también en red local |
| Dependencias con fallas conocidas | Análisis de dependencias en cada integración |
| Secretos fiscales en el repositorio | Regla del proyecto y análisis automático |

## 9. Lo que la seguridad no resuelve

El control interno depende de que la empresa asigne roles con criterio. La semilla de roles separa funciones; si el negocio da a una sola persona todos los permisos, el sistema lo registra pero no lo impide.
