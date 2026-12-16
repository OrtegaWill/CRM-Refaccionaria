import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { EmergenciaServicio } from './emergencia.servicio';

const P = '/api/v1/portal';

function montar() {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  return { s: TestBed.inject(EmergenciaServicio), ctl: TestBed.inject(HttpTestingController) };
}

describe('Portal: servicio de emergencia (IT-679c; SPEC-SYN-005 §5 bis propuesto)', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('lista y detalle son GET a su ruta', async () => {
    const { s, ctl } = montar();
    const l = s.lista();
    const pl = ctl.expectOne(`${P}/emergencias`);
    expect(pl.request.method).toBe('GET');
    pl.flush({ elementos: [] });
    expect(await l).toEqual({ ok: true, valor: [] });
    void s.detalle('em-7');
    const pd = ctl.expectOne(`${P}/emergencias/em-7`);
    expect(pd.request.method).toBe('GET');
    pd.flush({});
  });

  it('mutación 2: abrir es POST a la sucursal de la ruta con solo el motivo; cerrar, a la emergencia', () => {
    const { s, ctl } = montar();
    void s.abrir('suc-3', 'Corte de luz ficticio');
    const a = ctl.expectOne(`${P}/sucursales/suc-3/emergencia`);
    expect(a.request.method).toBe('POST');
    expect(a.request.body).toEqual({ motivo: 'Corte de luz ficticio' });
    expect(a.request.headers.has('Idempotency-Key')).toBe(false);
    a.flush({}, { status: 201, statusText: 'Created' });
    ctl.expectNone(`${P}/emergencias/suc-3/cerrar`);

    void s.pedirCierre('em-4', '');
    const c = ctl.expectOne(`${P}/emergencias/em-4/cerrar`);
    expect(c.request.method).toBe('POST');
    expect(c.request.body).toEqual({});
    c.flush({}, { status: 202, statusText: 'Accepted' });
    void s.pedirCierre('em-5', 'Volvió la luz');
    const c2 = ctl.expectOne(`${P}/emergencias/em-5/cerrar`);
    expect(c2.request.body).toEqual({ motivo: 'Volvió la luz' });
    c2.flush({}, { status: 202, statusText: 'Accepted' });
    ctl.expectNone(`${P}/sucursales/em-4/emergencia`);
  });

  it('mutación 2: credenciales GET, alta PUT con solo la contraseña y baja DELETE, sin cuerpo', () => {
    const { s, ctl } = montar();
    void s.credenciales('suc-1');
    const g = ctl.expectOne(`${P}/sucursales/suc-1/credenciales-emergencia`);
    expect(g.request.method).toBe('GET');
    g.flush({ elementos: [] });
    void s.darDeAlta('suc-1', 'usr-8', 'otra-ficticia-123');
    const pu = ctl.expectOne(`${P}/sucursales/suc-1/credenciales-emergencia/usr-8`);
    expect(pu.request.method).toBe('PUT');
    expect(pu.request.body).toEqual({ contrasena: 'otra-ficticia-123' });
    pu.flush({});
    void s.darDeBaja('suc-1', 'usr-8');
    const de = ctl.expectOne(`${P}/sucursales/suc-1/credenciales-emergencia/usr-8`);
    expect(de.request.method).toBe('DELETE');
    expect(de.request.body).toBeNull();
    de.flush({});
  });

  it('mutación 3: los códigos de emergencia se traducen; el 422 llega a su campo; sin red, estado 0', async () => {
    const { s, ctl } = montar();
    const casos: [number, object, string, string | undefined][] = [
      [
        409,
        { codigo: 'syn.emergencia.sucursal_en_linea', mensaje: 'x' },
        'La sucursal se conectó hace poco',
        undefined,
      ],
      [
        422,
        { codigo: 'syn.emergencia.no_configurada', mensaje: 'x' },
        'Falta capturar los minutos',
        undefined,
      ],
      [
        409,
        { codigo: 'syn.emergencia.activa', mensaje: 'x' },
        'Ya hay una emergencia abierta',
        undefined,
      ],
      [
        409,
        { codigo: 'syn.emergencia.transicion_invalida', mensaje: 'x' },
        'no está en un estado',
        undefined,
      ],
      [404, { codigo: 'core.no_existe', mensaje: 'x' }, 'Ya no existe', undefined],
      [
        422,
        {
          codigo: 'syn.datos_invalidos',
          mensaje: 'Datos',
          detalle: [{ campo: 'motivo', mensaje: 'Es obligatorio.' }],
        },
        'Datos',
        'Es obligatorio.',
      ],
    ];
    for (const [estado, cuerpo, texto, motivo] of casos) {
      const r = s.abrir('suc-1', 'm');
      ctl
        .expectOne(`${P}/sucursales/suc-1/emergencia`)
        .flush(cuerpo, { status: estado, statusText: 'x' });
      const v = await r;
      expect(v.ok).toBe(false);
      if (v.ok) continue;
      expect(v.error.estado).toBe(estado);
      expect(v.error.mensaje).toContain(texto);
      expect(v.error.campos?.['motivo']).toBe(motivo);
    }
    const alta = s.darDeAlta('suc-1', 'usr-1', 'corta');
    ctl.expectOne(`${P}/sucursales/suc-1/credenciales-emergencia/usr-1`).flush(
      {
        codigo: 'core.datos_invalidos',
        mensaje: 'x',
        detalle: [
          { campo: 'contrasena', mensaje: 'largo' },
          { campo: 'contrasena', mensaje: 'comun' },
        ],
      },
      { status: 422, statusText: 'x' },
    );
    const va = await alta;
    expect(va.ok).toBe(false);
    if (!va.ok) expect(va.error.campos?.['contrasena']).toContain('no tiene el largo');
    const red = s.pedirCierre('em-1', '');
    ctl.expectOne(`${P}/emergencias/em-1/cerrar`).error(new ProgressEvent('error'));
    const vr = await red;
    expect(vr.ok).toBe(false);
    if (!vr.ok) expect(vr.error.estado).toBe(0);
  });
});
