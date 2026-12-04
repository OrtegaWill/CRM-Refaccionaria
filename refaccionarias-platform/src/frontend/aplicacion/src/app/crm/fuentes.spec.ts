import type { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { configurar, limpiar } from '../../pruebas/aplicacion';
import { FuentesCrmServicio } from './fuentes';

// IT-123 (SPEC-CRM-001 §6.1, punto 10): `CrmServicio` llega en diferido y el comportamiento no cambia.
const CON = { fuentes: [{ tipo: 'ven.cotizacion', titulo: 'Cotizaciones' }], datos: [], total: 0 };
const SIN = { fuentes: [], datos: [], total: 0 };

async function peticiones(ctl: HttpTestingController, cuantas: number): Promise<TestRequest[]> {
  const todas: TestRequest[] = [];
  for (let i = 0; i < 50 && todas.length < cuantas; i++) {
    await new Promise((r) => setTimeout(r));
    todas.push(...ctl.match((r) => r.url.endsWith('/crm/seguimiento')));
  }
  expect(todas).toHaveLength(cuantas);
  return todas;
}

describe('Fuentes de Seguimiento (IT-123)', () => {
  afterEach(() => limpiar());

  for (const [nombre, cuerpo, estado, esperado] of [
    ['con fuentes se muestra', CON, 200, true],
    ['sin fuentes no se muestra', SIN, 200, false],
    ['una consulta que falla se muestra', {}, 500, true],
  ] as const) {
    it(nombre, async () => {
      const ctl = configurar([]);
      const fuentes = TestBed.inject(FuentesCrmServicio);
      const p = fuentes.consultar();
      const [r] = await peticiones(ctl, 1);
      expect(r!.request.method).toBe('GET');
      expect(r!.request.params.get('tamano')).toBe('1');
      r!.flush(cuerpo, { status: estado, statusText: 'x' });
      await p;
      expect(fuentes.mostrar()).toBe(esperado);
    });
  }

  it('una respuesta vieja que llega tarde no pisa a la nueva', async () => {
    const ctl = configurar([]);
    const fuentes = TestBed.inject(FuentesCrmServicio);
    const vieja = fuentes.consultar();
    const nueva = fuentes.consultar();
    const [a, b] = await peticiones(ctl, 2);
    b!.flush(CON);
    await nueva;
    a!.flush(SIN);
    await vieja;
    expect(fuentes.mostrar()).toBe(true);
  });
});
