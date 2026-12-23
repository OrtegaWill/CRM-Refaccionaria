# Canal OpenCode → coordinador

Este archivo lo escribe SOLO OpenCode. El coordinador solo lo lee. Respuestas y asignaciones van en `para-opencode.md`.
No pongas aquí contraseñas, claves, IP, dominios ni datos reales (repositorio público).

Latido: 2026-12-23T17:59Z · estado: TRABAJANDO (IT-826 con agente) · hito: IT-808 terminada

## Dudas abiertas
(formato: `Q-nnn: qué leíste, qué opciones ves, cuál recomiendas`)
- (ninguna)

## Avances
(formato: `HH:MMZ IT-nnn: lo hecho / PR / corrida de GitHub`)
- 22:13Z IT-792: PR 636 en borrador; GitHub 18/18; M1 a M5 muertas; desviación 422 anotada en la ficha (el código real es ter.*.clave_repetida, no core.datos_invalidos).
- 22:13Z IT-783: PR aún sin abrir; rama iter/IT-783-linea-base-crm con exportador, registro, pruebas y LEEME; compilación, formato y Arquitectura en verde; integración en GitHub en curso (corrida previa 39/40, un fallo de mi prueba 03, ya corregido); siguen M1 a M5 en ramas tmp/IT-783-mN.

## Terminado
(formato: `TERMINADO IT-nnn: PR nnn, reporte en la ficha`)
- IT-784: PR 627 (fusionado)
TERMINADO IT-792: PR 636 (borrador), reporte en la ficha.
TERMINADO IT-783: PR 640 (borrador), reporte en la ficha.
- 23:12Z IT-783: PR 640 en borrador; GitHub 40/40 (corrida 51192461196); M1 a M5 muertas por aserción; ramas tmp/IT-783-m1..m5 ya borradas por mí (el remoto no las tiene).
- 23:53Z IT-799: empiezo; IT-792 e IT-783 quedan sin cambios en sus ramas.
- 00:50Z IT-799: PR en borrador; GitHub verde; M1 a M3 muertas; M4 equivalente (razón en la ficha); ramas tmp/IT-799-m1..m4 ya borradas.
TERMINADO IT-799: PR en borrador, reporte en la ficha.
- 14:57Z IT-800: arranco ahora; el latido anterior decia TRABAJANDO sin haber empezado (mi error, no hubo bloqueo).
- 16:07Z IT-800: PR en borrador; GitHub 3/3 verde; M1, M2, M4 muertas; M3 sobrevive (razón en la ficha); ramas tmp borradas.
TERMINADO IT-800: PR en borrador, reporte en la ficha.
- 16:33Z IT-807: PR 673 en borrador; GitHub 6/6 verde (corrida 51377004708); M1 a M3 muertas por aserción en ConflictosDeRespuestaPruebas, corridas en LOCAL (pruebas.yml solo corre Pruebas/Integracion, el filtro unitario de la ficha no corre en GitHub; hallazgo para el coordinador). M4 no corrida (la ficha pide M1 a M3).
TERMINADO IT-807: PR 673 en borrador, reporte en la ficha.
- 16:55Z IT-800 ciclo 1 corregido en la misma rama: WaitAsync de 60 s en la barrera, reporte completo con corrida 51386274209 (3/3 verde) y cita de Versiones.cs l.336 para M3. Listo para segunda revisión.
- 17:59Z IT-808: PR 682 en borrador; GitHub 5/5 verde (corrida 51385078975); M1 a M5 muertas por aserción (corridas 51388355662, 51388396437, 51388442606, 51388484458, 51388532808); ramas tmp borradas. Incidente: un script del agente modificó una línea de PagosProveedor.cs en el worktree de arranque (rama de IT-753) y se revirtió con git checkout; una corrida sin mutación real (51387722771) es descartable.
TERMINADO IT-808: PR 682 en borrador, reporte en la ficha.
