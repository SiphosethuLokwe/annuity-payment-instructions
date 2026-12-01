#!/usr/bin/env bash
# Scenario M: the eligibility service is down (ANN-503503). Not rejected: retried with growing waits, then Failed for a person.
#   scripts/scenarios/m-eligibility-unavailable.sh
source "$(dirname "$0")/_scenario.sh"

title "M. Eligibility service unavailable"
publish ANN-503503 "$(activation_json ANN-503503)"

steps \
  "activation consumer| saved to the inbox.| $BP_CONSUMER" \
  "instruction creator| keep it running. The eligibility call fails -> stays Received, ProcessingAttempts goes up, retried with growing waits. After 5 attempts the inbox row is Failed (ELIGIBILITY_UNAVAILABLE). About 2.5 minutes. No instruction, no rejection: it's not the message's fault.| $BP_CREATOR (then CreateInstructionFromInboxHandler.ScheduleRetryOrFailAsync)"
