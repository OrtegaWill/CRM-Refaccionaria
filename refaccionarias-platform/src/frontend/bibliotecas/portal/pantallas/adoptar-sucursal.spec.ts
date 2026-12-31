import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { interceptorDelPortal } from '../portal.interceptor';
import { rutasDelPortal } from '../portal.rutas';
import { SesionDelPortal } from '../sesion-del-portal';
import { leerFicha } from './adoptar-sucursal';

const P = '/api/v1/portal';
const ADOPTAR = `${P}/sucursales/adoptar`;

const ficha = {
  formato: 1,
  organizacion: { id: '11111111-1111-4111-8111-111111111111', nombre: 'Organización Ficticia' },
  empresa: {
    id: '22222222-2222-4222-8222-222222222222',
    razonSocial: 'Alfa Ficticia',
    identificadorFiscal: 'XAXX010101000',
    moneda: 'MXN',
    zonaHoraria: 'America/Mexico_City',
    preciosConImpuesto: true,
  },
  sucursal: {
    id: '33333333-3333-4333-8333-333333333333',
    codigo: 'S01',
    nombre: 'Centro',
    zonaHoraria: null,
  },
  resumen: 'a'.repeat(64),
};
const TEXTO = JSON.stringify(ficha);

const empresa = { ...ficha.empresa, organizacionId: 'o-1', activo: true, version: 1 };
const sucursal = {
  id: ficha.sucursal.id,
  empresaId: ficha.empresa.id,
  codigo: 'S01',
  nombre: 'Centro',
  estado: 'activa',
  version: 1,
  zonaHoraria: null,
  zonaEfectiva: 'America/Mexico_City',
};

async function abrir() {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([interceptorDelPortal])),
      provideHttpClientTesting(),
      provideRouter([{ path: 'portal', children: rutasDelPortal }]),
    ],
  });
  const sesion = TestBed.inject(SesionDelPortal);
  sesion.entro('marca-uno');
  sesion.completo('marca-dos');
  const harness = await RouterTestingHarness.create('/portal/sucursales');
  const ctl = TestBed.inject(HttpTestingController);
  const raiz = (): HTMLElement => harness.fixture.nativeElement;
  const listo = async () => {
    for (let i = 0; i < 4; i++) {
      await new Promise((r) => setTimeout(r));
      harness.fixture.detectChanges();
    }
    await harness.fixture.whenStable();
  };
  const listas = async (pendiente = false) => {
    ctl
      .expectOne(`${P}/empresas`)
      .flush({ elementos: pendiente ? [{ ...empresa, lineaBasePendiente: true }] : [] });
    ctl
      .expectOne(`${P}/sucursales`)
      .flush({ elementos: pendiente ? [{ ...sucursal, lineaBasePendiente: true }] : [] });
    await listo();
  };
  await listo();
  await listas();
  const boton = (texto: string) =>
    Array.from(raiz().querySelectorAll('button')).find((b) => b.textContent?.trim() === texto)!;
  const activo = () => raiz().ownerDocument.activeElement as HTMLElement;
  const area = () => raiz().querySelector<HTMLTextAreaElement>('#portal-ficha')!;
  /** Con el teclado, Intro o espacio sobre el botón con foco disparan su `click`. */
  const pulsar = async (texto: string) => {
    const b = boton(texto);
    b.focus();
    expect(activo()).toBe(b);
    b.click();
    await listo();
  };
  const pegar = async (texto: string) => {
    area().value = texto;
    area().dispatchEvent(new Event('input'));
    await listo();
  };
  const escapar = async () => {
    activo().dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await listo();
  };
  const avisoDeError = () =>
    raiz().querySelector('[data-error-adopcion]')?.textContent?.trim() ?? '';
  const revisar = async () => {
    await pulsar('Adoptar sucursal existente');
    await pegar(TEXTO);
    await pulsar('Revisar ficha');
  };
  return {
    ctl,
    raiz,
    listo,
    listas,
    boton,
    activo,
    area,
    pulsar,
    pegar,
    escapar,
    avisoDeError,
    revisar,
  };
}

describe('Portal: adoptar sucursal existente (IT-727c; SPEC-SYN-003 §7.1)', () => {
  it('AC-727c-15: pegar, revisar y confirmar con teclado; cuerpo exacto, sin enviar antes; axe', async () => {
    const m = await abrir();
    await m.pulsar('Adoptar sucursal existente');
    expect(m.activo()).toBe(m.area());
    expect(await violacionesAxe(m.raiz())).toEqual([]);

    await m.pegar(`\uFEFF ${JSON.stringify(ficha, null, 2)}\r\n`);
    await m.pulsar('Revisar ficha');
    m.ctl.expectNone(ADOPTAR);
    expect(m.activo().id).toBe('portal-adoptar-revision');
    const revision = m.raiz().querySelector('[data-revision]')!.textContent;
    for (const dato of [
      'Organización Ficticia',
      'Alfa Ficticia',
      'XAXX010101000',
      'MXN',
      'America/Mexico_City',
      'S01',
      'Centro',
      'La de la empresa',
    ])
      expect(revision).toContain(dato);
    expect(await violacionesAxe(m.raiz())).toEqual([]);

    await m.pulsar('Confirmar y adoptar');
    const req = m.ctl.expectOne({ method: 'POST', url: ADOPTAR });
    expect(req.request.body).toEqual({ ficha });
    expect(req.request.headers.get('X-Marca-Portal')).toBe('marca-dos');
    expect((m.boton('Adoptando…') as HTMLButtonElement).disabled).toBe(true);
    await m.escapar();
    expect(m.raiz().querySelector('app-portal-adoptar-sucursal')).not.toBeNull();

    req.flush({ empresa, sucursal }, { status: 201, statusText: 'Created' });
    await m.listo();
    await m.listas(true);
    expect(m.raiz().querySelector('app-portal-adoptar-sucursal')).toBeNull();
    expect(m.raiz().querySelector('[data-aviso-adopcion]')?.textContent).toContain(
      'Se adoptó la sucursal Centro.',
    );
    expect(m.activo()).toBe(m.boton('Adoptar sucursal existente'));
    expect(m.raiz().querySelector('[data-solo-lectura]')).not.toBeNull();
    m.ctl.verify();
  });

  it('AC-727c-15: un 200 dice que ya estaba adoptada', async () => {
    const m = await abrir();
    await m.revisar();
    await m.pulsar('Confirmar y adoptar');
    m.ctl.expectOne(ADOPTAR).flush({ empresa, sucursal });
    await m.listo();
    await m.listas(true);
    expect(m.raiz().querySelector('[data-aviso-adopcion]')?.textContent).toContain(
      'ya estaba adoptada con esa ficha: no se cambió nada.',
    );
  });

  const rechazos: [string, number, object, string][] = [
    [
      'ficha alterada',
      422,
      { codigo: 'core.datos_invalidos', detalle: [{ campo: 'ficha', mensaje: 'x' }] },
      'se alteró al copiarla',
    ],
    [
      'dato no válido',
      422,
      {
        codigo: 'core.datos_invalidos',
        detalle: [{ campo: 'moneda', mensaje: 'Moneda de tres letras, del servidor.' }],
      },
      'El central no admite datos de la ficha: Moneda de tres letras, del servidor.',
    ],
    ['de otra organización', 404, { codigo: 'core.no_existe' }, 'no es de su organización'],
    [
      'identificador en uso',
      409,
      { codigo: 'core.adopcion.identificador_en_uso' },
      'ya está en uso en el central',
    ],
    [
      'organización con datos',
      409,
      { codigo: 'core.adopcion.organizacion_con_datos' },
      'solo se puede adoptar la primera',
    ],
    ['sin permiso', 403, { codigo: 'core.permiso.denegado' }, 'No tiene permiso'],
    [
      'otro rechazo',
      422,
      { codigo: 'core.licencia.tope_alcanzado', mensaje: 'Tope del servidor.' },
      'Tope del servidor.',
    ],
  ];

  for (const [nombre, estado, cuerpo, texto] of rechazos)
    it(`AC-727c-15: ${nombre} (${estado}) tiene su mensaje y deja la revisión`, async () => {
      const m = await abrir();
      await m.revisar();
      await m.pulsar('Confirmar y adoptar');
      m.ctl.expectOne(ADOPTAR).flush(cuerpo, { status: estado, statusText: 'x' });
      await m.listo();
      expect(m.avisoDeError()).toContain(texto);
      expect(m.raiz().querySelector('[data-revision]')).not.toBeNull();
      expect(m.activo()).toBe(m.boton('Confirmar y adoptar'));
      expect(await violacionesAxe(m.raiz())).toEqual([]);

      await m.pulsar('Cambiar la ficha');
      expect(m.activo()).toBe(m.area());
      expect(m.area().value).toBe(TEXTO);
      expect(m.avisoDeError()).toBe('');
      m.ctl.verify();
    });

  it('AC-727c-15: sin respuesta la ficha queda fija, se repite igual y al cerrar se releen las listas', async () => {
    const m = await abrir();
    await m.revisar();
    await m.pulsar('Confirmar y adoptar');
    m.ctl.expectOne(ADOPTAR).error(new ProgressEvent('error'));
    await m.listo();
    expect(m.avisoDeError()).toContain('No se confirmó si la sucursal se adoptó.');
    expect(m.boton('Cambiar la ficha')).toBeUndefined();

    await m.pulsar('Confirmar otra vez');
    const req = m.ctl.expectOne(ADOPTAR);
    expect(req.request.body).toEqual({ ficha });
    req.flush({}, { status: 503, statusText: 'x' });
    await m.listo();
    expect(m.avisoDeError()).toContain('No se confirmó');

    await m.escapar();
    await m.listas(true);
    expect(m.raiz().querySelector('app-portal-adoptar-sucursal')).toBeNull();
    expect(m.activo()).toBe(m.boton('Adoptar sucursal existente'));
  });

  it('AC-727c-15: lo pegado que no es una ficha se marca en su campo y no se envía; Escape cierra', async () => {
    const m = await abrir();
    await m.pulsar('Adoptar sucursal existente');
    await m.pulsar('Revisar ficha');
    expect(m.raiz().querySelector('#portal-ficha-error')?.textContent).toContain(
      'Pegue el contenido de la ficha',
    );
    expect(m.area().getAttribute('aria-invalid')).toBe('true');
    expect(m.activo()).toBe(m.area());
    expect(await violacionesAxe(m.raiz())).toEqual([]);

    await m.pegar(TEXTO.slice(0, -3));
    await m.pulsar('Revisar ficha');
    expect(m.raiz().querySelector('#portal-ficha-error')?.textContent).toContain(
      'no es una ficha de adopción completa',
    );
    expect(m.raiz().querySelector('[data-revision]')).toBeNull();

    await m.escapar();
    expect(m.raiz().querySelector('app-portal-adoptar-sucursal')).toBeNull();
    expect(m.activo()).toBe(m.boton('Adoptar sucursal existente'));
    m.ctl.verify();
  });

  it('AC-727c-15: formato, forma y tamaño de lo pegado', () => {
    expect(leerFicha(TEXTO)).toEqual({ ficha });
    const error = (cambio: object) => leerFicha(JSON.stringify({ ...ficha, ...cambio }));
    expect(error({ formato: 2 })).toEqual({ error: expect.stringContaining('formato') });
    for (const malo of [
      { organizacion: null },
      { empresa: { ...ficha.empresa, preciosConImpuesto: 'si' } },
      { sucursal: { ...ficha.sucursal, zonaHoraria: 1 } },
      { resumen: undefined },
    ])
      expect(error(malo)).toEqual({ error: expect.stringContaining('no es una ficha') });
    expect(error({ resumen: 'a'.repeat(9000) })).toEqual({
      error: expect.stringContaining('demasiado largo'),
    });
    expect(leerFicha('[]')).toEqual({ error: expect.stringContaining('no es una ficha') });
  });
});
