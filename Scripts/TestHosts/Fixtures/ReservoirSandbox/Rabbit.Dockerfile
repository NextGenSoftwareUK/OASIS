FROM rabbitmq@sha256:9cfb7e92ae7d296aec4d1ae799e431209f7ed57d55f9c929d95667d0ccf1c920
LABEL owner=sandy-gpt
COPY oasis-fixture/rabbitmq_delayed_message_exchange-3.13.0.ez /plugins/
RUN echo '3479180df03fa830fd59ccf638a60eee8f0e8261524a8616685522d7b8d9a9ee  /plugins/rabbitmq_delayed_message_exchange-3.13.0.ez' | sha256sum --check --status \
    && rabbitmq-plugins enable --offline rabbitmq_management rabbitmq_delayed_message_exchange
