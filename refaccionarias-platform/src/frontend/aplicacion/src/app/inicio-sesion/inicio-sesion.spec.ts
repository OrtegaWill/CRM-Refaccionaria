import { TestBed } from '@angular/core/testing';
import {
  MENSAJE_CREDENCIALES,
  MENSAJE_SESION_VENCIDA,
  MENSAJE_TERMINAL,
  SesionServicio,
} from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { InicioSesion } from './inicio-sesion';

describe('Inicio de sesión (IT-012, criterios 3 y 10)', () => {
  function montar() {
    const ctl = configurar();
    const f = TestBed.createComponent(InicioSesion);
    f.detectChanges();
    const el: HTMLElement = f.nativeElement;
    const campo = (etiqueta: string) =>
      Array.from(el.querySelectorAll('ui-campo'))
        .find((c) => c.querySelector('label')?.textContent === etiqueta)!
        .querySelector('input') as HTMLInputElement;
    const escribir = (etiqueta: string, valor: string) => {
      const i = campo(etiqueta);
      i.value = valor;
      i.dispatchEvent(new Event('input'));
    };
    /** Envía el formulario; devuelve lo que hay que esperar tras responder el servidor simulado. */
    const enviar = () => {
      el.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
      f.detectChanges();
      return async () => {
        await new Promise((r) => setTimeout(r));
        f.detectChanges();
      };
    };
    return { f, el, ctl, escribir, enviar, campo };
  }
  afterEach(limpiar);

  it('tiene usuario, contraseña (type=password) y un solo botón primario; axe sin violaciones', async () => {
    const { el, campo } = montar();
    expect(campo('Usuario').type).toBe('text');
    expect(campo('Contraseña').type).toBe('password');
    expect(el.querySelectorAll('button[data-variante="primario"]')).toHaveLength(1);
    expect(el.querySelector('h1')?.textContent).toBe('Iniciar sesión');
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('sin datos no llama al servidor y dice qué escribir', async () => {
    const { el, ctl, enviar } = montar();
    await enviar()();
    ctl.expectNone(`${API}/core/sesiones`);
    const errores = Array.from(el.querySelectorAll('.error')).map((e) => e.textContent);
    expect(errores).toEqual(['Escribe tu usuario.', 'Escribe tu contraseña.']);
  });

  const causas = [
    {
      nombre: 'usuario inexistente',
      cuerpo: { codigo: 'core.sesion.credenciales_o_acceso_no_validos' },
    },
    {
      nombre: 'contraseña mala',
      cuerpo: { codigo: 'core.sesion.credenciales_o_acceso_no_validos' },
    },
    {
      nombre: 'cuenta bloqueada',
      cuerpo: { codigo: 'core.sesion.cuenta_bloqueada', mensaje: 'Bloqueada 15 min' },
    },
  ];
  for (const causa of causas) {
    it(`401 por ${causa.nombre}: un solo mensaje, el del catálogo, con role=alert`, async () => {
      const { el, ctl, escribir, enviar } = montar();
      escribir('Usuario', 'cualquiera');
      escribir('Contraseña', 'x');
      const resolver = enviar();
      ctl.expectOne(`${API}/core/sesiones`).flush(causa.cuerpo, { status: 401, statusText: 'x' });
      await resolver();
      const alertas = el.querySelectorAll('ui-aviso[role="alert"]');
      expect(alertas).toHaveLength(1);
      expect(alertas[0].textContent?.trim()).toBe(MENSAJE_CREDENCIALES);
      expect(el.textContent).not.toMatch(/Bloqueada|existe/);
    });
  }

  it('403 de terminal: un mensaje distinto al de credenciales', async () => {
    const { el, ctl, escribir, enviar } = montar();
    escribir('Usuario', 'ana');
    escribir('Contraseña', 'x');
    const resolver = enviar();
    ctl
      .expectOne(`${API}/core/sesiones`)
      .flush({ codigo: 'core.sesion.dispositivo_no_autorizado' }, { status: 403, statusText: 'x' });
    await resolver();
    expect(el.querySelector('ui-aviso[role="alert"]')?.textContent?.trim()).toBe(MENSAJE_TERMINAL);
  });

  it('tras un error borra la contraseña (no queda en la pantalla) pero conserva el usuario', async () => {
    const { ctl, escribir, enviar, campo } = montar();
    escribir('Usuario', 'ana');
    escribir('Contraseña', 'secreta');
    const resolver = enviar();
    ctl.expectOne(`${API}/core/sesiones`).flush({}, { status: 401, statusText: 'x' });
    await resolver();
    expect(campo('Contraseña').value).toBe('');
    expect(campo('Usuario').value).toBe('ana');
  });

  it('con datos correctos abre la sesión con el usuario escrito (sin espacios sobrantes)', async () => {
    const { ctl, escribir, enviar } = montar();
    escribir('Usuario', '  ana ');
    escribir('Contraseña', 'secreta-123');
    const resolver = enviar();
    const r = ctl.expectOne(`${API}/core/sesiones`);
    expect(r.request.body).toEqual({ nombreAcceso: 'ana', contrasena: 'secreta-123' });
    r.flush(respuestaDeInicio());
    await resolver();
    expect(TestBed.inject(SesionServicio).estado()).toBe('activa');
  });

  it('avisa por qué volvió: sesión vencida o terminal rechazada', () => {
    const { f, el } = montar();
    const sesion = TestBed.inject(SesionServicio);
    sesion.cerrarLocal('vencida');
    f.detectChanges();
    expect(el.querySelector('ui-aviso[role="status"]')?.textContent?.trim()).toBe(
      MENSAJE_SESION_VENCIDA,
    );
    sesion.cerrarLocal('terminal');
    f.detectChanges();
    expect(el.querySelector('ui-aviso[role="status"]')?.textContent?.trim()).toBe(MENSAJE_TERMINAL);
  });

  it('nada del formulario se guarda en el navegador', async () => {
    const { ctl, escribir, enviar } = montar();
    escribir('Usuario', 'ana');
    escribir('Contraseña', 'secreta-123');
    const resolver = enviar();
    ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
    await resolver();
    const guardado = [localStorage, sessionStorage].flatMap((a) => Object.entries(a).flat());
    expect(guardado.join(' ')).not.toMatch(/acceso-|renovacion-|secreta/);
    expect(sessionStorage.length).toBe(0);
  });
});
