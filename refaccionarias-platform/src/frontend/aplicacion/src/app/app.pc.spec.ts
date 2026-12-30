import { TestBed } from '@angular/core/testing';
import { DispositivoServicio, MENSAJE_NO_SE_PUDO_BORRAR, SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  conSesion,
  conSesionConPc,
  configurar,
  configurarConPc,
  escribir,
  esperarPeticion,
  identidadDePrueba,
  limpiar,
  respuestaDeInicio,
  responderPermisos,
} from '../pruebas/aplicacion';
import { App } from './app';
import { INTERVALO_CENTRAL_MS } from './cascaron/cascaron';

async function montar(conIdentidad: boolean) {
  vi.stubGlobal('isSecureContext', true);
  vi.stubGlobal('indexedDB', {});
  const { ctl, almacen } = await configurarConPc(conIdentidad ? await identidadDePrueba() : null);
  const f = TestBed.createComponent(App);
  f.detectChanges();
  ctl.match(`${API}/core/salud`);
  await asentar(f);
  return { f, ctl, almacen, el: f.nativeElement as HTMLElement };
}

describe('Aplicación con la bandera pcConParDeClaves (IT-017)', () => {
  afterEach(() => {
    limpiar();
    vi.unstubAllGlobals();
    vi.useRealTimers();
  });

  it('AC-SYN-01: sin identidad de PC muestra «Activar esta computadora» en lugar del inicio de sesión', async () => {
    const { el } = await montar(false);
    expect(el.querySelector('app-activar-pc')).not.toBeNull();
    expect(el.querySelector('app-inicio-sesion')).toBeNull();
    expect(el.querySelector('app-cascaron')).toBeNull();
  });

  it('con identidad muestra el inicio de sesión', async () => {
    const { el } = await montar(true);
    expect(el.querySelector('app-inicio-sesion')).not.toBeNull();
    expect(el.querySelector('app-activar-pc')).toBeNull();
  });

  it('activar la PC lleva al inicio de sesión, sin recargar', async () => {
    const { f, el, ctl } = await montar(false);
    escribir(el.querySelector('input'), '12345678');
    boton(el, 'Activar esta computadora')?.click();
    (await esperarPeticion(ctl, `${API}/syn/activacion`)).flush(
      {
        dispositivoId: 'pc-9',
        sucursal: { id: 's', codigo: 'MAT', nombre: 'Matriz' },
        tipo: 'caja',
      },
      { status: 201, statusText: 'Created' },
    );
    await asentar(f);
    expect(el.querySelector('app-inicio-sesion')).not.toBeNull();
    expect(TestBed.inject(DispositivoServicio).dispositivoId()).toBe('pc-9');
  });

  it('axe: la pantalla de activación dentro de la aplicación, sin violaciones', async () => {
    const { el } = await montar(false);
    expect(await violacionesAxe(el)).toEqual([]);
  });

  describe('inicio de sesión desde una PC rechazada', () => {
    async function rechazada(motivo: string) {
      const m = await montar(true);
      const entradas = m.el.querySelectorAll('input');
      escribir(entradas[0], 'ana');
      escribir(entradas[1], 'secreta-123');
      boton(m.el, 'Entrar')?.click();
      (await esperarPeticion(m.ctl, `${API}/syn/desafios`)).flush(
        { codigo: 'core.sesion.dispositivo_no_autorizado', motivo },
        { status: 403, statusText: 'Forbidden' },
      );
      await asentar(m.f);
      return m;
    }

    it('SPEC-SYN-001 §5: con motivo revocada ofrece «Activar de nuevo» y no manda la contraseña', async () => {
      const m = await rechazada('revocada');
      m.ctl.expectNone(`${API}/core/sesiones`);
      expect(boton(m.el, 'Activar de nuevo')).not.toBeNull();
    });

    it('criterio 7: la identidad se borra solo al confirmar y entonces pide activar', async () => {
      const m = await rechazada('no-reconocida');
      boton(m.el, 'Activar de nuevo')?.click();
      await asentar(m.f);
      expect(m.almacen.valor).not.toBeNull();
      boton(m.el, 'Seguir aquí')?.click();
      await asentar(m.f);
      expect(m.almacen.valor).not.toBeNull();
      boton(m.el, 'Activar de nuevo')?.click();
      await asentar(m.f);
      boton(m.el, 'Borrar y activar de nuevo')?.click();
      await asentar(m.f);
      expect(m.almacen.valor).toBeNull();
      expect(m.el.querySelector('app-activar-pc')).not.toBeNull();
    });

    it('m3: si no se pudo borrar la identidad, lo dice y no finge el borrado', async () => {
      const m = await rechazada('revocada');
      m.almacen.borrar = async () => {
        throw new Error('sin permiso');
      };
      boton(m.el, 'Activar de nuevo')?.click();
      await asentar(m.f);
      boton(m.el, 'Borrar y activar de nuevo')?.click();
      await asentar(m.f);
      expect(m.almacen.valor).not.toBeNull();
      expect(m.el.querySelector('app-activar-pc')).toBeNull();
      expect(m.el.textContent).toContain(MENSAJE_NO_SE_PUDO_BORRAR);
    });

    it('con motivo suspendida explica que el administrador debe reactivarla y no ofrece borrar nada', async () => {
      const m = await rechazada('suspendida');
      expect(boton(m.el, 'Activar de nuevo')).toBeNull();
      expect(m.el.querySelector('[data-pc-suspendida]')?.textContent).toContain('reactive');
    });
  });

  describe('indicador de central en la barra superior (alcance 5)', () => {
    async function conCascaron() {
      const m = await montar(true);
      await conSesionConPc(m.ctl);
      m.f.detectChanges();
      await m.f.whenStable();
      m.f.detectChanges();
      return m;
    }

    it('IT-017, alcance 5: consulta GET /syn/estado y muestra «Central no configurado» sin alarma', async () => {
      const m = await conCascaron();
      const q = await esperarPeticion(m.ctl, `${API}/syn/estado`);
      expect(q.request.headers.get('X-Dispositivo')).toBe('pc-propia');
      q.flush({ internet: false, central: 'no-configurado' });
      await asentar(m.f);
      const insignia = m.el.querySelector('[data-central]') as HTMLElement;
      expect(insignia.textContent).toContain('Central no configurado');
      expect(m.el.querySelector('[data-central-aviso], [role="alert"] [data-central]')).toBeNull();
      expect(insignia.className).not.toMatch(/peligro/);
      expect(await violacionesAxe(m.el)).toEqual([]);
    });

    it('si la consulta falla no muestra nada ni alarma', async () => {
      const m = await conCascaron();
      (await esperarPeticion(m.ctl, `${API}/syn/estado`)).flush(
        {},
        { status: 500, statusText: 'x' },
      );
      await asentar(m.f);
      expect(m.el.querySelector('[data-central]')).toBeNull();
    });

    it('vuelve a consultar cada minuto mientras la sesión está activa', async () => {
      vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
      const m = await conCascaron();
      (await esperarPeticion(m.ctl, `${API}/syn/estado`)).flush({
        internet: true,
        central: 'no-configurado',
      });
      await vi.advanceTimersByTimeAsync(INTERVALO_CENTRAL_MS);
      m.ctl.expectOne(`${API}/syn/estado`).flush({ internet: true, central: 'no-configurado' });
    });

    it('IT-1336, AC-1336-1 y AC-1336-2: con el cambio de contraseña pendiente no pide GET /syn/estado; al cambiarla, de inmediato', async () => {
      const m = await montar(true);
      const sesion = TestBed.inject(SesionServicio);
      const p = sesion.iniciar('ana', 'provisional');
      (await esperarPeticion(m.ctl, `${API}/syn/desafios`)).flush({
        desafio: 'AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA',
        venceEn: '2026-12-30T12:01:00Z',
      });
      (await esperarPeticion(m.ctl, `${API}/core/sesiones`)).flush({
        ...respuestaDeInicio(),
        debeCambiarContrasena: true,
      });
      await p;
      responderPermisos(m.ctl, []);
      await asentar(m.f);
      await asentar(m.f);
      expect(m.el.querySelector('app-cambio-contrasena')).not.toBeNull();
      m.ctl.expectNone(`${API}/syn/estado`);
      const cambio = sesion.cambiarContrasena('provisional', 'abcd');
      m.ctl
        .expectOne(`${API}/core/sesiones/contrasena`)
        .flush(null, { status: 204, statusText: 'No Content' });
      await cambio;
      await asentar(m.f);
      // Sin esperar el minuto del intervalo.
      (await esperarPeticion(m.ctl, `${API}/syn/estado`)).flush({
        internet: true,
        central: 'no-configurado',
      });
      await asentar(m.f);
      expect(m.el.querySelector('[data-central]')?.textContent).toContain('Central no configurado');
    });

    it('criterio 9: con la bandera apagada no consulta nada de SYN', async () => {
      const ctl = configurar();
      const f = TestBed.createComponent(App);
      f.detectChanges();
      await conSesion(ctl);
      f.detectChanges();
      await f.whenStable();
      f.detectChanges();
      ctl.expectNone(`${API}/syn/estado`);
      expect((f.nativeElement as HTMLElement).querySelector('[data-central]')).toBeNull();
      expect(TestBed.inject(SesionServicio).estado()).toBe('activa');
    });
  });
});
