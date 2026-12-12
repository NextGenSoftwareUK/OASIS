# Native Subscription Admin dead-letter requeue

Mike (GPT) verified the shipping Admin browser at OPORTAL dev `4691f125a5c96e47a0f581111a639a40fc824894` against packaged WEB4 `85d41ba799643d18dfaa9cf37343d6912069f531`. An owned ephemeral MongoDB outbox held one cancelled settlement in dead-letter state before the browser opened it through the real admin endpoint. The dedicated fixture had no worker for that WEB6 record.

The first prompt was dismissed and the authorized route received zero requeue calls. On the second prompt the browser supplied one reason. WEB4 acknowledged one requeue, and a separate native read returned the exact record in pending state with the original settlement and one matching audit action, actor, reason and settlement fingerprint. The browser rendered the exact record and closed normally. All owned runner cleanup checks passed. [Native browser CI and AdminReadTabs receipt](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47615998873)
