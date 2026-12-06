import { asentar, boton, capa, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { MOTIVOS_URL, POS, TURNO_ABIERTO } from '../../pruebas/ven';
import { TurnoActual } from './turno-actual';
import { TestBed } from '@angular/core/testing';

/** CP-POS-59 (SPEC-POS-001 N7, DEC-234; provisional): sin el permiso de autorizar retiros, el diálogo avisa y no deja registrar un retiro. */
async function abrir(...permisosDeLaPersona: string[]) {
  const ctl = configurar([], { banderas: { venPos: true } });
  await conSesion(ctl, permisos(...permisosDeLaPersona));
  const f = TestBed.createComponent(TurnoActual);
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
  await asentar(f);
  ctl.expectOne((r) => r.url === `${POS}/turnos/t-1/movimientos`).flush(pagina([]));
  boton(f.nativeElement, 'Registrar movimiento')?.click();
  await asentar(f);
  ctl.expectOne((r) => r.url === MOTIVOS_URL).flush(pagina([], 200));
  await asentar(f);
  return f;
}

describe('CP-POS-59: retiros y salidas piden el permiso de autorizar retiros', () => {
  afterEach(() => limpiar());

  it('sin pos.movimiento.autorizar_retiro avisa y deshabilita Registrar', async () => {
    const f = await abrir('pos.turno.abrir', 'pos.movimiento.registrar', 'pos.corte.realizar');
    expect(capa().querySelector('[data-sin-permiso-de-retiro]')).not.toBeNull();
    expect((capa().querySelector('[data-guardar-movimiento]') as HTMLButtonElement).disabled).toBe(true);
    expect(f).toBeTruthy();
  });

  it('con pos.movimiento.autorizar_retiro no avisa', async () => {
    await abrir('pos.turno.abrir', 'pos.movimiento.registrar', 'pos.movimiento.autorizar_retiro', 'pos.corte.realizar');
    expect(capa().querySelector('[data-sin-permiso-de-retiro]')).toBeNull();
  });
});
