---
name: revision-acotada
description: Lista de comprobación y formato de reporte para revisar una iteración o un paquete de la plataforma ERP + CRM en modo acotado (DEC-105 y DEC-107). Usar al empezar cualquier revisión o pasada corta, y al escribir en una ficha las mutaciones que deben morir.
---

# Revisión acotada

**Lees** el diff contra main, la ficha y los archivos tocados. **Corres** solo las pruebas filtradas de lo tocado (skill `pruebas-y-ci`). La batería completa es la CI: `gh pr checks` sobre el HEAD que revisas **es evidencia válida**, también para lint, axe y formato. No marques como «no verificado» lo que la CI ya comprobó.

## Comprueba, en este orden

1. **Reserva:** ningún archivo fuera de la ficha. Si hay uno, FALLA.
2. **Criterios de la ficha,** uno por uno, con la prueba que los demuestra.
3. **Contrato exacto:** rutas, cuerpos, códigos y nombres de campo. Si servidor e interfaz van en el paquete, contrasta los dos lados.
4. **Aislamiento:** empresa y sucursal salen de la sesión. En SQL directo, busca consultas sin `empresa_id` y textos concatenados.
5. **Autorización:** a qué queda ligada (acción, documento, importe, solicitante), un solo uso y quién puede aprobar.
6. **Secretos y costos:** que no salgan en respuestas, errores, bitácora ni registros.
7. **Pruebas débiles:** usan la constante del código, datos inventados en vez del caso real, o nunca ejercen la concurrencia.

## Mutaciones: 3 como máximo, donde más duele

Las que ya sobrevivieron alguna vez:
- quitar el importe o el documento de lo que autoriza una autorización;
- sacar un dato de la huella de una simulación;
- quitar la empresa o la sucursal de una consulta;
- cambiar el contador por `MAX + 1`, o quitar el `FOR UPDATE`;
- cambiar un algoritmo o una bandera que la prueba lee del propio código.

Cada una en una copia propia bajo `/tmp/claude-$(id -u)/`, y con una falla limpia, no por cuelgue.

## Reporte: 20 líneas (35 si el paquete trae dos)

- **PASA o FALLA por iteración.** FALLA exige un hallazgo concreto; lo que no pudiste comprobar va aparte, como «no verificado».
- **Bloqueantes** y **menores,** con `archivo:línea` y cómo se reproduce.
- Resultado de cada mutación.
- Ciclo (1 o 2 de 2). Al segundo fallo, escala al coordinador.
- `Limpieza: sin procesos ni contenedores propios`.

No corriges código, no haces demos (son del aprobador) y no tocas los worktrees de los programadores (`~/wt/`).

**Tu copia (L26):** `git worktree add --detach "/tmp/claude-$(id -u)/<tu-carpeta>" <commit>`; al terminar, `git worktree remove <tu-carpeta>`. Nunca uses `checkout`, `switch`, `stash` ni `restore` en la carpeta principal del repositorio: es la carpeta de trabajo del coordinador.
