import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Banderas, MENSAJE_CREDENCIALES, SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  conSesion,
  configurar,
  escribir,
  limpiar,
  responderPermisos,
} from '../../pruebas/aplicacion';
import { PantallaBloqueo } from './pantalla-bloqueo';

const VERIFICAR = `${API}/core/sesiones/verificar`;

async function montar(banderas: Partial<Banderas>) {
  const ctl = configurar([], { banderas });
  await conSesion(ctl, []);
  TestBed.inject(SesionServicio).bloquear();
  const f = TestBed.createComponent(PantallaBloqueo);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

async function intentar(
  m: Awaited<ReturnType<typeof montar>>,
  contrasena: string,
  ctl = m.ctl,
): Promise<HttpTestingController> {
  escribir(m.el.querySelector('#contrasena-bloqueo'), contrasena);
  boton(m.el, 'Desbloquear')?.click();
  await asentar(m.f);
  return ctl;
}

describe('Pantalla de bloqueo con intentos restantes (IT-016, criterio 6)', () => {
  afterEach(limpiar);

  it.each([4, 2, 1])(
    'bandera encendida: con %i intentos restantes lo dice con ese número exacto',
    async (n) => {
      const m = await montar({ verificarParaDesbloquear: true });
      await intentar(m, 'mala');
      m.ctl.expectOne(VERIFICAR).flush({ intentosRestantes: n }, { status: 401, statusText: 'x' });
      await asentar(m.f);
      const texto = m.el.querySelector('ui-aviso')?.textContent ?? '';
      expect(texto).toContain(n === 1 ? 'Te queda 1 intento' : `Te quedan ${n} intentos`);
      expect(m.el.querySelector('[data-cuenta-bloqueada]')).toBeNull();
      expect(m.el.querySelector('input')?.value).toBe('');
    },
  );

  it('con 0 intentos muestra que la cuenta quedó bloqueada y cómo seguir: avisar al administrador', async () => {
    const m = await montar({ verificarParaDesbloquear: true });
    await intentar(m, 'mala');
    m.ctl.expectOne(VERIFICAR).flush({ intentosRestantes: 0 }, { status: 401, statusText: 'x' });
    await asentar(m.f);
    const aviso = m.el.querySelector('[data-cuenta-bloqueada]');
    expect(aviso?.textContent).toContain('Cuenta bloqueada');
    expect(aviso?.textContent).toContain('Avisa al administrador');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('con la contraseña correcta, 204 quita el bloqueo sin abrir sesión nueva', async () => {
    const m = await montar({ verificarParaDesbloquear: true });
    await intentar(m, 'secreta-123');
    m.ctl.expectOne(VERIFICAR).flush(null, { status: 204, statusText: 'No Content' });
    await asentar(m.f);
    expect(TestBed.inject(SesionServicio).estado()).toBe('activa');
    m.ctl.expectNone(`${API}/core/sesiones`);
  });

  it('bandera apagada: se comporta como antes (sesión nueva y mensaje uniforme, sin intentos)', async () => {
    const m = await montar({});
    await intentar(m, 'mala');
    m.ctl.expectNone(VERIFICAR);
    m.ctl
      .expectOne(`${API}/core/sesiones`)
      .flush({ intentosRestantes: 3 }, { status: 401, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('ui-aviso')?.textContent).toContain(MENSAJE_CREDENCIALES);
    expect(m.el.textContent).not.toContain('intentos');
    void responderPermisos;
  });

  it('axe sin violaciones con el aviso de intentos', async () => {
    const m = await montar({ verificarParaDesbloquear: true });
    await intentar(m, 'mala');
    m.ctl.expectOne(VERIFICAR).flush({ intentosRestantes: 3 }, { status: 401, statusText: 'x' });
    await asentar(m.f);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
