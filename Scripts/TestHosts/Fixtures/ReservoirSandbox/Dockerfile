FROM node@sha256:23d8c295bddde37ad2ca6bfc81fb236aec83ee2a919411aeb520fcde195f98fe
LABEL owner=sandy-gpt
WORKDIR /indexer
ENV HUSKY=0
COPY . .
RUN yarn install --frozen-lockfile && yarn turbo run build --filter=@reservoir0x/indexer... && yarn cache clean
RUN curl --fail --silent --show-error --location --proto '=https' \
    'https://binaries.soliditylang.org/bin/soljson-v0.8.24+commit.e11b9ed9.js' -o /tmp/oasis-soljson.cjs \
    && echo '11b054b55273ec55f6ab3f445eb0eb2c83a23fed43d10079d34ac3eabe6ed8b1  /tmp/oasis-soljson.cjs' | sha256sum --check --status
