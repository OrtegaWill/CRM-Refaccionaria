import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { seccionVisible } from '@nucleo/sesion/permisos';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { routes } from '../app.routes';
import { DATOS_SECCIONES, prefijosDe } from '../cascaron/secciones';

// IT-073 (SPEC-FIS-001 §6.1 punto 17): ruta, guardias y bandera `fis`. Los literales son propios (L4).
const permisos = (...nombres: string[]) => nombres.map((permiso) => ({ permiso, limite: null }));

async function abrir(fis: boolean, lista: { permiso: string; limite: null }[]) {
  const ctl = configurar(routes, { banderas: { fis, core002: true } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: lista });
  await Promise.resolve();
  const h = await RouterTestingHarness.create();
  const pedidas: string[] = [];
  let falla = false;
  await h.navigateByUrl('/administracion/fiscal').catch(() => (falla = true));
  for (let i = 0; i < 4; i++) {
    await asentar(h.fixture);
    await new Promise((r) => setTimeout(r));
    ctl.match(() => true).forEach((r) => pedidas.push(r.request.url));
  }
  return { url: TestBed.inject(Router).url, falla, pedidas };
}

const aFiscal = (urls: string[]) => urls.filter((u) => u.startsWith(`${API}/fis/`));

describe('Ruta de configuración fiscal (IT-073; SPEC-FIS-001 §6.1 punto 17)', () => {
  afterEach(limpiar);

  it('con la bandera apagada no hay ruta ni peticiones a /fis', async () => {
    const r = await abrir(false, permisos('fis.emisor.administrar', 'core.usuario.administrar'));
    expect(r.url).not.toContain('fiscal');
    expect(aFiscal(r.pedidas)).toEqual([]);
  });

  for (const permiso of ['fis.emisor.administrar', 'fis.clave.administrar']) {
    it(`encendida, ${permiso} la abre y consulta la preparación`, async () => {
      const r = await abrir(true, permisos(permiso, 'core.usuario.administrar'));
      expect(r.url).toBe('/administracion/fiscal');
      expect(r.pedidas).toContain(`${API}/fis/preparacion`);
    });
  }

  it('encendida y sin permiso de emisor ni de claves, no entra y no pide nada a /fis', async () => {
    const r = await abrir(true, permisos('fis.factura.emitir', 'core.usuario.administrar'));
    expect(r.url).toBe('/administracion/usuarios');
    expect(aFiscal(r.pedidas)).toEqual([]);
  });
});

describe('Sección de Administración con `fis` (IT-073)', () => {
  it('IT-120: la global y la consulta habilitan la sección; otro permiso de FIS no', () => {
    const seccion = DATOS_SECCIONES.find((s) => s.id === 'administracion')!;
    const prefijos = prefijosDe(seccion, { banderas: { fis: true } as never });
    for (const p of ['fis.global.emitir', 'fis.comprobante.consultar'])
      expect(seccionVisible(permisos(p), prefijos)).toBe(true);
    expect(seccionVisible(permisos('fis.factura.emitir'), prefijos)).toBe(false);
  });

  it('Administración se habilita con emisor o claves solo si la bandera está encendida', () => {
    const seccion = DATOS_SECCIONES.find((s) => s.id === 'administracion')!;
    const apagada = prefijosDe(seccion, { banderas: { fis: false } as never });
    const encendida = prefijosDe(seccion, { banderas: { fis: true } as never });
    // IT-711 e IT-1324: los dos permisos exactos de SYN valen sin bandera; el resto sigue siendo solo `core.`.
    const sinBandera = ['syn.version.confirmar', 'syn.salto_folios.solicitar'];
    expect(apagada.filter((p) => !sinBandera.includes(p))).toEqual(['core.']);
    expect(apagada.some((p) => p.startsWith('fis.'))).toBe(false);
    expect(encendida.filter((p) => !sinBandera.includes(p))).toEqual([
      'core.',
      'fis.emisor.',
      'fis.clave.',
      'fis.global.emitir',
      'fis.comprobante.consultar',
    ]);
  });
});
