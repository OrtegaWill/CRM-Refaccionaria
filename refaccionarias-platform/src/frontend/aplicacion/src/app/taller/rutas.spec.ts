import { TestBed } from '@angular/core/testing';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { routes } from '../app.routes';
import { DATOS_SECCIONES, prefijosDe, seccionHabilitada } from '../cascaron/secciones';

// IT-389 (SPEC-TAL-001 §6.1, punto 8): bandera apagada y permisos de las pantallas de TAL.
const permisos = (...nombres: string[]) => nombres.map((permiso) => ({ permiso, limite: null }));

async function abrir(taller: boolean, lista: { permiso: string; limite: null }[], url: string) {
  const ctl = configurar(routes, { banderas: { taller } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: lista });
  await Promise.resolve();
  const h = await RouterTestingHarness.create();
  const pedidas: string[] = [];
  await h.navigateByUrl(url);
  for (let i = 0; i < 3; i++) {
    await asentar(h.fixture);
    await new Promise((r) => setTimeout(r));
    ctl
      .match(() => true)
      .forEach((r) => {
        pedidas.push(r.request.url);
        r.flush(
          r.request.url.includes('/tal/tablero') ? { columnas: [] } : { datos: [], total: 0 },
        );
      });
  }
  return { h, pedidas, el: h.fixture.nativeElement as HTMLElement };
}

describe('Sección «Taller» y su bandera (IT-389)', () => {
  it('apagada: sin entrada de menú activa (la sección no existe para el riel ni para «Ir a»)', () => {
    const s = DATOS_SECCIONES.find((x) => x.id === 'taller')!;
    expect(seccionHabilitada(s, { banderas: { taller: false } })).toBe(false);
    expect(prefijosDe(s, { banderas: { taller: false } })).toEqual([]);
    expect(seccionHabilitada(s, { banderas: { taller: true } })).toBe(true);
  });
});

describe('Rutas de «Taller» y su bandera (IT-389)', () => {
  afterEach(() => limpiar());

  it('apagada: /taller/recepcion no muestra la recepción y no sale ninguna petición a /tal', async () => {
    const m = await abrir(
      false,
      permisos('tal.orden.abrir', 'tal.orden.consultar'),
      '/taller/recepcion',
    );
    expect(m.el.querySelector('app-taller-recepcion')).toBeNull();
    expect(m.pedidas.filter((u) => u.includes('/tal/'))).toEqual([]);
  });

  it('encendida y con permiso: /taller/recepcion abre el asistente', async () => {
    const m = await abrir(
      true,
      permisos('tal.orden.abrir', 'tal.orden.consultar'),
      '/taller/recepcion',
    );
    expect(m.el.querySelector('app-taller-recepcion')).not.toBeNull();
    expect(m.pedidas.some((u) => u.includes('/tal/listas-verificacion'))).toBe(true);
  });

  it('sin «tal.orden.abrir» la recepción no abre y «Recibir unidad» no aparece en la lista', async () => {
    const m = await abrir(true, permisos('tal.orden.consultar'), '/taller/recepcion');
    expect(m.el.querySelector('app-taller-recepcion')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const l = await abrir(true, permisos('tal.orden.consultar'), '/taller/ordenes');
    expect(l.el.querySelector('app-taller-ordenes')).not.toBeNull();
    expect(l.el.querySelector('[data-recibir]')).toBeNull();
  });

  it('sin «tal.asignacion.administrar» no se abre la configuración; con él, sí', async () => {
    const sin = await abrir(true, permisos('tal.orden.consultar'), '/taller/configuracion');
    expect(sin.el.querySelector('app-taller-configuracion')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const con = await abrir(true, permisos('tal.asignacion.administrar'), '/taller/configuracion');
    expect(con.el.querySelector('app-taller-configuracion')).not.toBeNull();
  });

  it('«Surtido» pide tal.refaccion.entregar (IT-552)', async () => {
    const sin = await abrir(true, permisos('tal.orden.consultar'), '/taller/surtido');
    expect(sin.el.querySelector('app-taller-surtido')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const con = await abrir(
      true,
      permisos('tal.orden.consultar', 'tal.refaccion.entregar'),
      '/taller/surtido',
    );
    expect(con.el.querySelector('app-taller-surtido')).not.toBeNull();
    expect(con.pedidas.some((u) => u.includes('/tal/surtido-pendiente'))).toBe(true);
  });

  it('«Mis trabajos» y «Técnicos y bahías» piden su permiso (IT-555)', async () => {
    const sin = await abrir(true, permisos('tal.orden.consultar'), '/taller/mis-trabajos');
    expect(sin.el.querySelector('app-taller-mis-trabajos')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const mec = await abrir(true, permisos('tal.actividad.registrar'), '/taller/mis-trabajos');
    expect(mec.el.querySelector('app-taller-mis-trabajos')).not.toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const no = await abrir(true, permisos('tal.actividad.registrar'), '/taller/tecnicos-bahias');
    expect(no.el.querySelector('app-taller-tecnicos-bahias')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const si = await abrir(true, permisos('tal.asignacion.administrar'), '/taller/tecnicos-bahias');
    expect(si.el.querySelector('app-taller-tecnicos-bahias')).not.toBeNull();
  });
});

describe('Tablero y expediente (IT-576)', () => {
  afterEach(() => limpiar());

  it('piden «tal.orden.consultar_todas»: sin él no abren ni se pide nada', async () => {
    for (const url of ['/taller/tablero', '/taller/unidades/u-1']) {
      const m = await abrir(true, permisos('tal.orden.consultar'), url);
      expect(m.el.querySelector('app-taller-tablero, app-taller-expediente')).toBeNull();
      expect(m.el.textContent).not.toContain('Tablero');
      expect(m.pedidas.filter((u) => /tablero|expediente/.test(u))).toEqual([]);
      limpiar();
      TestBed.resetTestingModule();
    }
    const con = await abrir(true, permisos('tal.orden.consultar_todas'), '/taller/tablero');
    expect(con.el.querySelector('app-taller-tablero')).not.toBeNull();
  });
});
