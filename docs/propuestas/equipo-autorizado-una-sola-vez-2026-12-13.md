# Propuesta: autorizar cada equipo una sola vez

Fecha: 2026-12-13. Estado: propuesta, sin aprobar. Cambia SPEC-SYN-001 y ADR-016 (DEC-032: lo decide Ortega). No se
programa hasta su aprobación. Antecedentes: `autorizacion-de-dispositivos-como-funciona-hoy-2026-12-08.md`,
`autorizacion-de-pc-por-certificado-2026-12-07.md` y `autorizacion_dispositivos_v2.md`.

## Objetivo
Un equipo autorizado sigue autorizado al cambiar de navegador o de perfil, al borrar los datos del navegador y al entrar
por otra dirección del mismo servidor. El código se captura una sola vez por equipo.

## Por qué hoy no pasa
La identidad del equipo es una llave que guarda cada navegador para cada dirección. Nada que viva dentro del navegador
(cookies, almacenamiento local) puede compartirse entre navegadores: la identidad tiene que quedar en el sistema operativo.

## Opciones
| | 1. Certificado del equipo | 2. Servicio instalado en cada equipo | 3. Cookie o almacenamiento del navegador |
|---|---|---|---|
| Sirve al cambiar de navegador | Sí en Edge y Chrome; Firefox necesita un ajuste | Sí, en todos | **No** |
| Software nuevo en cada equipo | No: un guion, una vez | Sí, un programa que corre siempre | No |
| Llave protegida | Almacén de Windows, no exportable | DPAPI o TPM | Dentro del navegador |
| Trabajo (estimado) | 3 a 5 días | 6 a 9 días | No resuelve |

**Recomendación: opción 1.** La identificación por IP, dirección MAC o nombre del equipo queda descartada: se falsifica
con facilidad.

## Cómo funcionaría
1. El administrador da de alta el equipo y obtiene el código de 8 dígitos (igual que hoy).
2. En el equipo se corre **una vez** el guion que hoy instala la confianza (`confiar-pc`), con el código.
3. El guion crea la llave en el almacén de Windows y el servidor de la sucursal le firma un certificado.
4. El guion configura Edge y Chrome para presentarlo solo, sin preguntar.
5. Al iniciar sesión, el servidor reconoce el equipo por su certificado, con cualquier navegador.
6. Suspender y revocar siguen en la misma pantalla y aplican en la petición siguiente.

## Qué se conserva
- Teléfonos, tabletas y equipos sin el guion siguen con el método actual (una autorización por navegador). Además, la
  aplicación pedirá almacenamiento persistente para que el navegador no la borre.
- Los equipos ya activados siguen funcionando hasta que se les corra el guion; no hay que reactivar todo el mismo día.

## Límites
- Reinstalar Windows o cambiar de equipo exige un código nuevo.
- Hay que respaldar la autoridad certificadora de la sucursal junto con la base; si se pierde, se reautorizan los equipos.
- **Sin verificar:** que un certificado sirva a todas las cuentas de Windows del mismo equipo, y el comportamiento en
  Firefox. Primero va una prueba de 1 día en tu equipo Windows; si falla, se revisa la opción 2.

## Decisiones
1. ¿Opción 1 (certificado) u opción 2 (servicio)?
2. ¿«Una sola vez» por equipo para todas las cuentas de Windows, o por cuenta?
3. ¿Entra antes del instalador que está en preparación, o en el siguiente? Recomendado: en el siguiente.

## Anexo: opciones para PC y dispositivos móviles (2026-12-13, sin verificar en equipos)
| Opción | PC | Android / iPhone | Cambia de navegador | Para la persona |
|---|---|---|---|---|
| A. Certificado por equipo | Guion una vez | Instalar un perfil o archivo a mano | PC: sí (Firefox con ajuste). Móvil: Chrome o Safari | No pide nada |
| B. Llave de acceso (passkey) del sistema | Windows Hello | Huella, rostro o PIN | Sí | Gesto en cada inicio de sesión |
| C. Mixto: certificado en PC; en móvil, aplicación web instalada con almacenamiento persistente | Guion una vez | Igual que hoy | PC: sí. Móvil: no (se usa uno solo) | No pide nada |
| D. Servicio instalado | Sí | **No aplica** | PC: sí | No pide nada |

Riesgos de B: exige entrar por nombre de servidor, no por IP; en teléfonos la llave suele sincronizarse con la cuenta de
Google o Apple y podría aparecer en otro equipo (hay que rechazar llaves sincronizables, lo que puede excluir teléfonos);
en una PC es por cuenta de Windows. Aplicación nativa queda fuera por las reglas del proyecto.

**Recomendación:** C.
