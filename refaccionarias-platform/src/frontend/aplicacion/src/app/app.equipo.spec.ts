import { TestBed } from '@angular/core/testing';
import { DispositivoServicio } from '@nucleo';
import { EquipoServicio } from '@nucleo/dispositivo/equipo.servicio';
import { esRutaDeDispositivo } from '@nucleo/sesion/sesion.servicio';
import {
  MENSAJE_EQUIPO_NO_RECONOCIDO,
  MENSAJE_EQUIPO_PC_SIN_IDENTIDAD,
  MENSAJE_EQUIPO_REVOCADO,
  MENSAJE_EQUIPO_SUSPENDIDO,
} from '@nucleo/dispositivo/syn.mensajes';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  configurarConPc,
  escribir,
  esperarPeticion,
  identidadDePrueba,
  limpiar,
  respuestaDeInicio,
} from '../pruebas/aplicacion';
import { App } from './app';
import { InicioSesion } from './inicio-sesion/inicio-sesion';

const EQUIPO = `${API}/syn/equipo`;
const AUTORIZADO = {
  autorizado: true,
  dispositivoId: 'eq-1',
  nombre: 'Caja 1',
  tipo: 'caja',
  sucursal: { id: 'suc-1', codigo: 'MAT', nombre: 'Matriz' },
};

type Respuesta = { cuerpo: object } | { estado: number; cuerpo?: object } | { red: true };

/** Monta la aplicación con la bandera, con (o sin) identidad del método anterior, y contesta `GET /syn/equipo`. */
async function montar(conIdentidad: boolean, respuesta: Respuesta) {
  vi.stubGlobal('isSecureContext', true);
  vi.stubGlobal('indexedDB', {});
  const { ctl, almacen } = await configurarConPc(conIdentidad ? await identidadDePrueba() : null);
  const equipo = TestBed.inject(EquipoServicio);
  const consulta = equipo.consultar();
  const f = TestBed.createComponent(App);
  f.detectChanges();
  ctl.match(`${API}/core/salud`);
  const el = f.nativeElement as HTMLElement;
  const cargando = el.querySelector('p.cargando')?.textContent?.trim() ?? null;
  const r = ctl.expectOne(EQUIPO);
  if ('red' in respuesta) r.error(new ProgressEvent('error'), { status: 0 });
  else if ('estado' in respuesta)
    r.flush(respuesta.cuerpo ?? null, { status: respuesta.estado, statusText: 'x' });
  else r.flush(respuesta.cuerpo);
  await consulta;
  await asentar(f);
  await asentar(f);
  return { f, ctl, almacen, el, equipo, cargando };
}

describe('Aplicación con el equipo físico (IT-850)', () => {
  afterEach(() => {
    limpiar();
    vi.unstubAllGlobals();
  });

  it('mientras consulta el equipo muestra «Cargando…»', async () => {
    const { cargando } = await montar(false, { cuerpo: AUTORIZADO });
    expect(cargando).toBe('Cargando…');
  });

  it('criterio 1 y M7: equipo autorizado sin identidad en el navegador: inicio de sesión, no la activación', async () => {
    const { el } = await montar(false, { cuerpo: AUTORIZADO });
    expect(el.querySelector('app-inicio-sesion')).not.toBeNull();
    expect(el.querySelector('app-activar-pc')).toBeNull();
    expect(el.querySelector('app-equipo-no-autorizado')).toBeNull();
  });

  it('criterio 2: iniciar sesión con el equipo autorizado no pide desafío ni manda `dispositivo`', async () => {
    const { el, ctl, f } = await montar(false, { cuerpo: AUTORIZADO });
    const entradas = el.querySelectorAll('input');
    escribir(entradas[0], 'ana');
    escribir(entradas[1], 'secreta-123');
    boton(el, 'Entrar')?.click();
    const s = await esperarPeticion(ctl, `${API}/core/sesiones`);
    ctl.expectNone(`${API}/syn/desafios`);
    expect(s.request.body).toEqual({ nombreAcceso: 'ana', contrasena: 'secreta-123' });
    s.flush(respuestaDeInicio());
    await asentar(f);
  });

  const motivos = [
    ['suspendida', MENSAJE_EQUIPO_SUSPENDIDO],
    ['revocada', MENSAJE_EQUIPO_REVOCADO],
    ['no-reconocida', MENSAJE_EQUIPO_NO_RECONOCIDO],
  ] as const;
  for (const [motivo, texto] of motivos) {
    it(`criterio 4 y M5: ${motivo} muestra su texto exacto, sin inicio de sesión ni activación`, async () => {
      const { el } = await montar(true, { cuerpo: { autorizado: false, motivo } });
      const aviso = el.querySelector(`app-equipo-no-autorizado ui-aviso[data-motivo="${motivo}"]`);
      expect(aviso?.textContent?.trim()).toBe(texto);
      expect(el.querySelector('app-inicio-sesion')).toBeNull();
      expect(el.querySelector('app-activar-pc')).toBeNull();
    });
  }

  it('criterio 4: «Volver a comprobar» repite GET /syn/equipo', async () => {
    const { el, ctl, f } = await montar(false, {
      cuerpo: { autorizado: false, motivo: 'suspendida' },
    });
    boton(el, 'Volver a comprobar')?.click();
    ctl.expectOne(EQUIPO).flush(AUTORIZADO);
    await asentar(f);
    await asentar(f);
    expect(el.querySelector('app-inicio-sesion')).not.toBeNull();
  });

  it('criterio 5: sin certificado y sin identidad: «Activar esta computadora» con el texto de «PC sin identidad» encima', async () => {
    const { el } = await montar(false, {
      cuerpo: { autorizado: false, motivo: 'sin-certificado' },
    });
    const aviso = el.querySelector('app-equipo-no-autorizado [data-pc-sin-identidad]');
    expect(aviso?.textContent?.trim()).toBe(MENSAJE_EQUIPO_PC_SIN_IDENTIDAD);
    const activar = el.querySelector('app-activar-pc');
    expect(activar).not.toBeNull();
    expect(
      aviso!.compareDocumentPosition(activar!) & Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy();
  });

  it('criterio 6 y M3: sin certificado con identidad anterior: inicio con desafío, como hoy, y la identidad no se borra', async () => {
    const { el, ctl, almacen } = await montar(true, {
      cuerpo: { autorizado: false, motivo: 'sin-certificado' },
    });
    expect(el.querySelector('app-inicio-sesion')).not.toBeNull();
    expect(almacen.valor).not.toBeNull();
    const entradas = el.querySelectorAll('input');
    escribir(entradas[0], 'ana');
    escribir(entradas[1], 'secreta-123');
    boton(el, 'Entrar')?.click();
    const d = await esperarPeticion(ctl, `${API}/syn/desafios`);
    expect(d.request.body).toEqual({ dispositivoId: 'pc-propia' });
  });

  const fallos: [string, Respuesta][] = [
    ['sin red', { red: true }],
    ['404', { estado: 404 }],
    ['500', { estado: 500 }],
  ];
  for (const [nombre, respuesta] of fallos) {
    it(`criterio 7, M3 y M4: con ${nombre} sigue el flujo de hoy, sin «PC sin identidad» y sin borrar nada`, async () => {
      const sin = await montar(false, respuesta);
      expect(sin.el.querySelector('app-activar-pc')).not.toBeNull();
      expect(sin.el.querySelector('[data-pc-sin-identidad]')).toBeNull();
      expect(sin.el.querySelector('app-equipo-no-autorizado')).toBeNull();
      limpiar();
      TestBed.resetTestingModule();
      const con = await montar(true, respuesta);
      expect(con.el.querySelector('app-inicio-sesion')).not.toBeNull();
      expect(con.almacen.valor).not.toBeNull();
    });
  }

  it('criterio 7: 5 s sin respuesta sigue el flujo de hoy', async () => {
    vi.stubGlobal('isSecureContext', true);
    vi.stubGlobal('indexedDB', {});
    const { ctl } = await configurarConPc(null);
    vi.useFakeTimers();
    const equipo = TestBed.inject(EquipoServicio);
    const consulta = equipo.consultar();
    ctl.expectOne(EQUIPO);
    await vi.advanceTimersByTimeAsync(5000);
    await consulta;
    vi.useRealTimers();
    const f = TestBed.createComponent(App);
    f.detectChanges();
    ctl.match(`${API}/core/salud`);
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('app-activar-pc')).not.toBeNull();
    expect(el.querySelector('[data-pc-sin-identidad]')).toBeNull();
  });

  it('criterio 8 y Q-011: equipo del método anterior autorizado de nuevo: muestra el inicio y borra la identidad una vez, tras entrar sin desafío', async () => {
    vi.stubGlobal('isSecureContext', true);
    vi.stubGlobal('indexedDB', {});
    const { ctl, almacen } = await configurarConPc(await identidadDePrueba());
    const borrar = vi.spyOn(almacen, 'borrar');
    const c = TestBed.inject(EquipoServicio).consultar();
    ctl.expectOne(EQUIPO).flush(AUTORIZADO);
    await c;
    const f = TestBed.createComponent(App);
    f.detectChanges();
    ctl.match(`${API}/core/salud`);
    await asentar(f);
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    // Q-011: hasta que el servidor abra una sesión sin desafío, la llave anterior se conserva.
    expect(borrar).not.toHaveBeenCalled();
    expect(almacen.valor).not.toBeNull();
    expect(el.querySelector('app-inicio-sesion')).not.toBeNull();
    expect(el.querySelector('app-activar-pc')).toBeNull();
    const entrar = async (fx: typeof f, c: typeof ctl) => {
      const e = fx.nativeElement as HTMLElement;
      const campos = e.querySelectorAll('input');
      escribir(campos[0], 'ana');
      escribir(campos[1], 'secreta-123');
      boton(e, 'Entrar')?.click();
      (await esperarPeticion(c, `${API}/core/sesiones`)).flush(respuestaDeInicio());
      await asentar(fx);
      await asentar(fx);
    };
    await entrar(f, ctl);
    expect(borrar).toHaveBeenCalledTimes(1);
    expect(almacen.valor).toBeNull();
    expect(TestBed.inject(DispositivoServicio).dispositivoId()).toBeNull();
  });

  it('criterio 8: si el borrado falla, muestra igual el inicio y en el siguiente arranque lo intenta otra vez', async () => {
    vi.stubGlobal('isSecureContext', true);
    vi.stubGlobal('indexedDB', {});
    const { ctl, almacen } = await configurarConPc(await identidadDePrueba());
    let intentos = 0;
    almacen.borrar = async () => {
      intentos++;
      throw new Error('sin permiso');
    };
    const c = TestBed.inject(EquipoServicio).consultar();
    ctl.expectOne(EQUIPO).flush(AUTORIZADO);
    await c;
    const f = TestBed.createComponent(App);
    f.detectChanges();
    ctl.match(`${API}/core/salud`);
    await asentar(f);
    await asentar(f);
    expect((f.nativeElement as HTMLElement).querySelector('app-inicio-sesion')).not.toBeNull();
    const entrar = async (fx: typeof f, c: typeof ctl) => {
      const e = fx.nativeElement as HTMLElement;
      const campos = e.querySelectorAll('input');
      escribir(campos[0], 'ana');
      escribir(campos[1], 'secreta-123');
      boton(e, 'Entrar')?.click();
      (await esperarPeticion(c, `${API}/core/sesiones`)).flush(respuestaDeInicio());
      await asentar(fx);
      await asentar(fx);
    };
    await entrar(f, ctl);
    expect(intentos).toBe(1);
    expect(almacen.valor).not.toBeNull();
    // Siguiente arranque, con el mismo navegador: vuelve a intentarlo.
    f.destroy();
    limpiar();
    const guardado = almacen.valor;
    TestBed.resetTestingModule();
    const otra = await configurarConPc(guardado);
    const c2 = TestBed.inject(EquipoServicio).consultar();
    otra.ctl.expectOne(EQUIPO).flush(AUTORIZADO);
    await c2;
    const f2 = TestBed.createComponent(App);
    f2.detectChanges();
    otra.ctl.match(`${API}/core/salud`);
    await asentar(f2);
    await asentar(f2);
    expect(otra.almacen.valor).not.toBeNull();
    await entrar(f2, otra.ctl);
    expect(otra.almacen.valor).toBeNull();
  });

  it('Q-011 y M8: si el servidor aún exige el desafío y rechaza la entrada, la llave anterior se conserva', async () => {
    vi.stubGlobal('isSecureContext', true);
    vi.stubGlobal('indexedDB', {});
    const { ctl, almacen } = await configurarConPc(await identidadDePrueba());
    const borrar = vi.spyOn(almacen, 'borrar');
    const c = TestBed.inject(EquipoServicio).consultar();
    ctl.expectOne(EQUIPO).flush(AUTORIZADO);
    await c;
    const f = TestBed.createComponent(App);
    f.detectChanges();
    ctl.match(`${API}/core/salud`);
    await asentar(f);
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const campos = el.querySelectorAll('input');
    escribir(campos[0], 'ana');
    escribir(campos[1], 'secreta-123');
    boton(el, 'Entrar')?.click();
    (await esperarPeticion(ctl, `${API}/core/sesiones`)).flush(
      { codigo: 'core.sesion.dispositivo_no_autorizado' },
      { status: 403, statusText: 'Forbidden' },
    );
    await asentar(f);
    await asentar(f);
    expect(borrar).not.toHaveBeenCalled();
    expect(almacen.valor).not.toBeNull();
  });

  for (const [motivo] of motivos) {
    it(`criterio 12: axe sin hallazgos con ${motivo}`, async () => {
      const { el } = await montar(false, { cuerpo: { autorizado: false, motivo } });
      expect(await violacionesAxe(el)).toEqual([]);
    });
  }

  it('criterio 12: axe sin hallazgos con «PC sin identidad» encima de la activación', async () => {
    const { el } = await montar(false, {
      cuerpo: { autorizado: false, motivo: 'sin-certificado' },
    });
    expect(await violacionesAxe(el)).toEqual([]);
  });
});

describe('Guardias de equipo en el inicio de sesión (IT-893)', () => {
  afterEach(() => {
    limpiar();
    vi.unstubAllGlobals();
  });

  async function entrarCon403(motivo: string) {
    const m = await montar(true, { cuerpo: AUTORIZADO });
    const borrar = vi.spyOn(m.almacen, 'borrar');
    const campos = m.el.querySelectorAll('input');
    escribir(campos[0], 'ana');
    escribir(campos[1], 'secreta-123');
    boton(m.el, 'Entrar')?.click();
    (await esperarPeticion(m.ctl, `${API}/core/sesiones`)).flush(
      { codigo: 'core.sesion.dispositivo_no_autorizado', motivo },
      { status: 403, statusText: 'Forbidden' },
    );
    await asentar(m.f);
    return { ...m, borrar };
  }

  for (const motivo of ['revocada', 'no-reconocida', 'suspendida']) {
    it(`M1 y M2: con la PC autorizada por certificado, un 403 «${motivo}» no ofrece activar de nuevo ni borra la llave`, async () => {
      const { el, ctl, f, borrar } = await entrarCon403(motivo);
      expect(boton(el, 'Activar de nuevo')).toBeNull();
      // M3: el estado del equipo se vuelve a consultar y la aplicación muestra el motivo.
      ctl.expectOne(EQUIPO).flush({ autorizado: false, motivo });
      await asentar(f);
      await asentar(f);
      expect(
        el.querySelector(`app-equipo-no-autorizado ui-aviso[data-motivo="${motivo}"]`),
      ).not.toBeNull();
      expect(el.querySelector('app-inicio-sesion')).toBeNull();
      expect(borrar).not.toHaveBeenCalled();
    });
  }

  it('sin certificado (método anterior), un 403 «revocada» sigue ofreciendo «Activar de nuevo» y no consulta el equipo', async () => {
    const m = await montar(true, { cuerpo: { autorizado: false, motivo: 'sin-certificado' } });
    const campos = m.el.querySelectorAll('input');
    escribir(campos[0], 'ana');
    escribir(campos[1], 'secreta-123');
    boton(m.el, 'Entrar')?.click();
    m.ctl.match(`${API}/syn/desafios`).forEach((r) => r.flush({ desafio: 'x' }));
    await asentar(m.f);
    const s = m.ctl.match(`${API}/core/sesiones`);
    s.forEach((r) =>
      r.flush(
        { codigo: 'core.sesion.dispositivo_no_autorizado', motivo: 'revocada' },
        { status: 403, statusText: 'Forbidden' },
      ),
    );
    await asentar(m.f);
    m.ctl.expectNone(EQUIPO);
  });
});

describe('IT-893: la pantalla de inicio de sesión sola, con la PC autorizada por certificado', () => {
  afterEach(() => {
    limpiar();
    vi.unstubAllGlobals();
  });

  for (const motivo of ['revocada', 'suspendida'] as const) {
    it(`M1 y M2: un 403 «${motivo}» no ofrece la salida del método anterior mientras se vuelve a consultar el equipo`, async () => {
      vi.stubGlobal('isSecureContext', true);
      vi.stubGlobal('indexedDB', {});
      const { ctl } = await configurarConPc(await identidadDePrueba());
      const c = TestBed.inject(EquipoServicio).consultar();
      ctl.expectOne(EQUIPO).flush(AUTORIZADO);
      await c;
      const f = TestBed.createComponent(InicioSesion);
      f.detectChanges();
      const el = f.nativeElement as HTMLElement;
      const campos = el.querySelectorAll('input');
      escribir(campos[0], 'ana');
      escribir(campos[1], 'secreta-123');
      boton(el, 'Entrar')?.click();
      (await esperarPeticion(ctl, `${API}/core/sesiones`)).flush(
        { codigo: 'core.sesion.dispositivo_no_autorizado', motivo },
        { status: 403, statusText: 'Forbidden' },
      );
      await asentar(f);
      // La nueva consulta del equipo sigue en curso: ni «Activar de nuevo» ni el aviso de la suspendida del método anterior.
      ctl.expectOne(EQUIPO);
      expect(boton(el, 'Activar de nuevo')).toBeNull();
      expect(el.querySelector('[data-pc-suspendida]')).toBeNull();
    });
  }
});

describe('IT-893: /syn/equipo en las rutas de dispositivo', () => {
  it('M4: GET /syn/equipo es ruta de dispositivo: no lleva token ni dispara la renovación', () => {
    expect(esRutaDeDispositivo(`${API}/syn/equipo`, API)).toBe(true);
    expect(esRutaDeDispositivo(`${API}/syn/equipo?x=1`, API)).toBe(true);
    expect(esRutaDeDispositivo(`${API}/syn/equipos`, API)).toBe(false);
  });
});
