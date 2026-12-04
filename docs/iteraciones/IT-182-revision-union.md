# IT-182 — revisión de la unión con IT-174 (commit 0b29f7a4)

**Veredicto: PASA.** Solo lectura de diff y código; no se compiló ni se corrieron pruebas. El verde de `npm run verificar` que
anota la ficha queda sin verificar por esta revisión (lo confirma la CI).

## Comprobado

- El commit toca solo `inventarios/ajuste-formulario-envio.spec.ts` y la ficha IT-182; no cambia código de producto.
- Artefacto de la «recarga»: `enElAire` es del módulo (`nucleo/comun/operacion-con-diario.ts`, declarado antes de la clase) y solo
  se limpia cuando responde el envío. Dos casos H2-2 dejaban un `POST` con `ANTERIOR` sin contestar; con eso `consultarEntrada`
  convierte un 404 posterior en «desconocido». En una recarga real la memoria se vacía. `soltarEnvio` los contesta sin quitar
  ninguna aserción.
- Cambio intencional: tras `descartar()` cambia `vuelta` y `consultarEntrada` devuelve `null` sin resolver el diario. El panel
  nuevo vuelve a consultar. La prueba corre para ajuste y traspaso; el reparto 4 + 1 por tipo es deducción de lectura.
- La prueba no se debilitó en lo observable: ahora exige anotación conservada, segunda consulta, diario resuelto con su 404,
  envío bloqueado hasta confirmar y el mismo identificador en el `POST`.
- H2-2 de SPEC-INV-002 sigue: el adaptador guarda el identificador por reutilizar ante el 404
  (`ajuste-formulario-envio.ts`, `consulta`) y `avisarRecuperadas` toma el de la recuperada «no».
- Protección de IT-182 sin cambios; sus pruebas siguen en `operacion-con-diario.spec.ts` (líneas 262, 296, 325 y 345).

## Observación (no bloquea)

En «cerrar mientras se consulta», la segunda consulta con 404 vuelve a guardar el identificador, así que la prueba ya no fija por
sí sola que el 404 tardío lo guarde. No se pierde, porque la anotación del diario se conserva. Si se quiere fijar, basta
comprobar `porReutilizar` justo después del `flush` tardío.
