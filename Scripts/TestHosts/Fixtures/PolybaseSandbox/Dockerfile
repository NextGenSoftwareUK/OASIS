FROM rust:1.79-bookworm@sha256:b4d248f36b7dbe19219f736a1b8b70dec94cbcc5f91f0fc62e88b7101a9475c4 AS build
RUN apt-get update && apt-get install -y --no-install-recommends ca-certificates curl git protobuf-compiler libprotobuf-dev libclang-dev libssl-dev libglib2.0-dev && rm -rf /var/lib/apt/lists/*
WORKDIR /src
RUN curl --fail --silent --show-error --retry 2 \
      https://codeload.github.com/polybase/polybase-db/tar.gz/2ba30639f63bdf0c2df1a02d4698467c94fb4f0f -o /tmp/polybase.tar.gz && \
    echo '7401658534810dfa6569aba8a82cb858516284c9fedf40c49e7beb9e17a1ceac  /tmp/polybase.tar.gz' | sha256sum --check && \
    tar -xzf /tmp/polybase.tar.gz --strip-components=1 && rm /tmp/polybase.tar.gz
ENV CARGO_NET_GIT_FETCH_WITH_CLI=true CARGO_PROFILE_DEV_DEBUG=0 CXXFLAGS="-include cstdint"
RUN rustup component add rustfmt && cargo build --locked --bin polybase -j 2

FROM debian:bookworm-slim@sha256:311f7a192fd9a92b165a86b32fa3aae9005b11849bfb1db2d4fd784559ee464f
RUN apt-get update && apt-get install -y --no-install-recommends ca-certificates libssl3 libgcc-s1 libstdc++6 libglib2.0-0 && rm -rf /var/lib/apt/lists/*
COPY --from=build /src/target/debug/polybase /usr/local/bin/polybase
ENTRYPOINT ["/usr/local/bin/polybase"]
