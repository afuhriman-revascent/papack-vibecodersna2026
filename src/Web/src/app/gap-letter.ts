import { Component, computed, input } from '@angular/core';
import { EvaluationTrace } from './pack.service';
import { FACILITY, gapQuestion, isUnknown, letterFacts } from './workflow';

/** The gap request an ordering office fills in and faxes back. Used on the desk's Ask step and the printable /gap page. */
@Component({
  selector: 'app-gap-letter',
  template: `
    <p class="eyebrow">Gap request</p>
    <h1>To: {{ office() }}</h1>
    <p class="letter-from">
      From: {{ facility.name }} · Phone {{ facility.phone }} · Return fax <strong>{{ facility.fax }}</strong>
    </p>

    <dl class="letter-facts">
      <div><dt>Patient</dt><dd>{{ facts().patient }}</dd></div>
      <div><dt>Date of birth</dt><dd>{{ facts().dob }}</dd></div>
      <div><dt>Member ID</dt><dd>{{ facts().memberId }}</dd></div>
      <div><dt>Exam</dt><dd>{{ facts().exam }}</dd></div>
      <div><dt>CPT</dt><dd>{{ facts().cpt }}</dd></div>
      <div><dt>Date of service</dt><dd>To be scheduled</dd></div>
    </dl>

    @if (trace().checklist.length === 0) {
      <p>Nothing to send. The fax already answers {{ trace().ruleId || 'the rule' }}.</p>
    } @else {
      <p>
        We cannot complete prior authorization until these are answered. Please fill in each line and fax this page
        back to {{ facility.fax }}.
      </p>
      <ol class="letter-list letter-questions">
        @for (item of trace().checklist; track item.criterionId) {
          <li>
            <span class="question">{{ question(item) }}:</span>
            <span class="blank" aria-hidden="true"></span>
            @if (unknown(item)) {
              <span class="letter-note">The fax does not say either way. Please answer it. We will not assume.</span>
            }
          </li>
        }
      </ol>
      <p class="letter-sign">
        Completed by: <span class="blank" aria-hidden="true"></span>
        Date: <span class="blank blank--short" aria-hidden="true"></span>
      </p>
      @if (trace().ruleId) {
        <p class="letter-rule">Requested under {{ trace().ruleId }}.</p>
      }
    }
  `,
})
export class GapLetter {
  readonly trace = input.required<EvaluationTrace>();
  readonly office = input.required<string>();
  readonly facility = FACILITY;
  readonly facts = computed(() => letterFacts(this.trace()));
  readonly question = gapQuestion;
  readonly unknown = isUnknown;
}
