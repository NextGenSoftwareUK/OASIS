# Native NFT collection mint and verification

Mike (GPT) ran the shipping OPORTAL form at dev `4691f125a5c96e47a0f581111a639a40fc824894`. WEB4 source `2f5abe3b5b0c4e9b031f720f05fcb60d94e921d8` pinned ONODE Core `60869db505d6f0c1d64e886f743b76cdf6cbe22b`. The clean package used the immutable digest `sha256:fe288a368258de60ba8db0560719861d4e7910322d9d71843380a5f36e910e6f`.

The test created an owned native Metaplex collection. The browser selected its real Collection Public Key and set Wait Till NFT Verified, Wait For Verify to 40 seconds and Retry Every to 2 seconds. The native provider mapping carries those three inputs. Private Agave independently finalized the child mint, verification and exactly one token at the owned recipient. The verification transaction used both the exact collection and Metaplex program. WEB4 reread the same stored collection key and NFT identity.

The earlier browser verifier incorrectly rejected a populated collection key before forwarding the request. The corrected gate validates the exact owned key. CI removed the isolated validator, ledger, network and database volumes. [Passing native CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47614570927) [Candidate image build](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47612507844)
